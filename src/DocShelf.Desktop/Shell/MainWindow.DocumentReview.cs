using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DocShelf.Core;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private readonly DocumentReviewStore REVIEW_STORE = new();
        private readonly CancellationTokenSource LIBRARY_BASELINE_CANCELLATION = new();
        private readonly SemaphoreSlim HISTORY_WRITE_GATE = new(1);
        private readonly Dictionary<string, CancellationTokenSource> PENDING_HISTORY_CAPTURES = new(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        private string? _reviewPath;
        private string? _requestedReviewPath;
        private int _reviewReadRequest;
        private bool _updatingHistoryVersions;

        private sealed record DocumentChange(DocumentVersion Version, IReadOnlyList<MarkdownSectionChange> Sections);

        private bool IsDocumentReviewOpen => _reviewPath is not null;

        private static bool SupportsDocumentHistory(string path)
        {
            return !LocalDocumentPaths.IsPlainText(path) && !IsQuickStartDocument(path);
        }

        private void ResetDocumentReview(string? nextPath)
        {
            ClearOpenDocumentReview();
            if (!string.Equals(_requestedReviewPath, nextPath, StringComparison.OrdinalIgnoreCase))
            {
                _requestedReviewPath = null;
            }
        }

        private async Task InitializeDocumentBaselines_async(IEnumerable<string> paths, string? workspaceRoot, CancellationToken token)
        {
            foreach (string path in paths)
            {
                token.ThrowIfCancellationRequested();
                if (SupportsDocumentHistory(path) && !REVIEW_STORE.Exists(path))
                {
                    await CaptureDocumentHistory_async(path, workspaceRoot, token, initialize: true);
                }
            }
        }

        private async Task<bool> CaptureDocumentHistory_async(string path, string? root, CancellationToken token,
            bool initialize = false, bool recovered = false, bool reset = false, string? savedText = null)
        {
            try
            {
                await HISTORY_WRITE_GATE.WaitAsync(token);
                try
                {
                    if (initialize && REVIEW_STORE.Exists(path))
                    {
                        return false;
                    }
                    return await Task.Run(async () =>
                    {
                        string text = savedText ?? (await ReadDocumentText_async(path, root, token)).Text;
                        token.ThrowIfCancellationRequested();
                        return REVIEW_STORE.Capture(path, text, recovered, reset, initialize);
                    }, token);
                }
                finally
                {
                    HISTORY_WRITE_GATE.Release();
                }
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return false;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or JsonException)
            {
                Trace.TraceWarning("Could not capture document history: {0}", exception.Message);
                return false;
            }
        }

        private async Task CheckDocumentHistory_async(DocumentTab tab, bool recovered, string? savedText = null)
        {
            if (_isClosed || !SupportsDocumentHistory(tab.Path) || (recovered && PENDING_HISTORY_CAPTURES.ContainsKey(tab.Path)))
            {
                return;
            }

            try
            {
                if (await CaptureDocumentHistory_async(tab.Path, GetPreviewRoot(tab), LIBRARY_BASELINE_CANCELLATION.Token, recovered: recovered, savedText: savedText)
                    && !_isClosed && _reviewPath == tab.Path)
                {
                    await ReadDocumentHistory_async(tab.Path);
                }
            }
            catch (OperationCanceledException) when (_isClosed)
            {
            }
        }

        private async Task QueueDocumentHistory_async(string path, string? root)
        {
            if (!SupportsDocumentHistory(path))
            {
                return;
            }

            if (PENDING_HISTORY_CAPTURES.TryGetValue(path, out CancellationTokenSource? previous))
            {
                previous.Cancel();
            }
            using var request = CancellationTokenSource.CreateLinkedTokenSource(LIBRARY_BASELINE_CANCELLATION.Token);
            PENDING_HISTORY_CAPTURES[path] = request;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), request.Token);
                if (!_readerSettings.AutoRefresh || (!IsKnownUpdateDocument(path) && CurrentDocumentPath != path))
                {
                    return;
                }
                if (await CaptureDocumentHistory_async(path, root, request.Token) && !_isClosed && _reviewPath == path)
                {
                    await ReadDocumentHistory_async(path);
                }
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested)
            {
            }
            finally
            {
                if (PENDING_HISTORY_CAPTURES.TryGetValue(path, out CancellationTokenSource? active) && active == request)
                {
                    PENDING_HISTORY_CAPTURES.Remove(path);
                }
            }
        }

        private void UpdateDocumentReviewControls()
        {
            bool showReader = !IsSettingsOrSupportOpen && _activeDocumentTab is not null;
            bool showReview = showReader && IsDocumentReviewOpen;
            bool showError = _documentLoadErrorTxt.Text is not null;
            _documentReviewPanel.IsVisible = showReview;
            _documentReviewIndex.IsVisible = showReview;
            _documentOutlinePanel.IsVisible = !showReview;
            _documentReadingActions.IsVisible = !showReview;
            _documentLoadErrorPanel.IsVisible = showReader && !showReview && showError;
            _documentWebView.IsVisible = showReader && !showReview && !showError;
            _documentReviewBtn.IsVisible = showReader && (showReview || (_readyPage is { } page && SupportsDocumentHistory(page.DocumentPath)));
            _documentReviewBtn.SetResourceReference(ContentControl.ContentProperty, showReview ? "UiReviewBackToDocument" : "UiDocumentHistory");
            UpdateDocumentEditControls();
            UpdatePinnedReader();
        }

        private async void OnDocumentReviewActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (IsDocumentReviewOpen)
            {
                ClearOpenDocumentReview();
                UpdateDocumentControls();
                await RefreshDocument_async();
            }
            else if (_readyPage is { } page && SupportsDocumentHistory(page.DocumentPath))
            {
                await ShowDocumentHistory_async(page.DocumentPath);
            }
        }

        private Task ShowDocumentHistory_async(string path)
        {
            RELOAD_TIMER.Stop();
            _loadCancellation?.Cancel();
            _documentExportCancellation?.Cancel();
            ClearOpenDocumentReview();
            _reviewPath = path;
            SetHistoryStatus("UiHistoryLoading");
            UpdateDocumentControls();
            _historyVersionsList.Focus();
            return ReadDocumentHistory_async(path);
        }

        private async Task ReadDocumentHistory_async(string path)
        {
            int request = ++_reviewReadRequest;
            DocumentChange[] changes;
            try
            {
                changes = await Task.Run(() =>
                {
                    DocumentVersion[] versions = REVIEW_STORE.Load(path);
                    var entries = new List<DocumentChange>();
                    for (int index = versions.Length - 1; index > 0; index--)
                    {
                        entries.Add(new DocumentChange(versions[index], MarkdownReview.Compare(versions[index - 1].Text, versions[index].Text)));
                    }
                    return entries.ToArray();
                });
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                if (!_isClosed && _reviewPath == path && request == _reviewReadRequest)
                {
                    _historyClearBtn.IsEnabled = true;
                    SetHistoryStatus("UiHistoryReadError");
                }
                return;
            }

            if (_isClosed || _reviewPath != path || request != _reviewReadRequest)
            {
                return;
            }

            DateTimeOffset? selectedVersion = (_historyVersionsList.SelectedItem as ListBoxItem)?.Tag is DocumentChange selected
                ? selected.Version.CapturedAt : null;
            int selectedIndex = selectedVersion is null ? -1 : Array.FindIndex(changes, change => change.Version.CapturedAt == selectedVersion);
            _updatingHistoryVersions = true;
            try
            {
                _historyVersionsList.Items.Clear();
                foreach (DocumentChange change in changes)
                {
                    var time = new TextBlock { Text = change.Version.CapturedAt.ToLocalTime().ToString("G"), FontWeight = FontWeight.SemiBold };
                    string summary = AppText.Format("UiReviewChangedSections", change.Sections.Count);
                    if (change.Version.Recovered)
                    {
                        summary += $" · {AppText.Get("UiHistoryRecoveredShort")}";
                    }
                    var detail = new TextBlock { Text = summary, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 11 };
                    detail.SetResourceReference(TextBlock.ForegroundProperty, "ReaderMuted");
                    var row = new StackPanel { Spacing = 2, Children = { time, detail } };
                    var item = new ListBoxItem { Tag = change, Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch };
                    if (change.Version.Recovered)
                    {
                        ToolTip.SetTip(item, AppText.Get("UiHistoryRecovered"));
                    }
                    _historyVersionsList.Items.Add(item);
                }
                if (changes.Length > 0)
                {
                    _historyVersionsList.SelectedIndex = Math.Max(0, selectedIndex);
                }
            }
            finally
            {
                _updatingHistoryVersions = false;
            }

            if (selectedIndex < 0)
            {
                UpdateSelectedHistoryVersion();
            }

            _historyClearBtn.IsEnabled = changes.Length > 0;
            if (changes.Length > 0)
            {
                _historyStatusTxt.IsVisible = false;
            }
            else
            {
                SetHistoryStatus("UiHistoryEmpty");
            }
        }

        private void UpdateOpenReviewText()
        {
            if (_reviewPath is { } path)
            {
                if (_historyVersionsList.SelectedItem is ListBoxItem { Tag: DocumentChange change })
                {
                    ShowHistorySections(change, _reviewSectionsList.SelectedIndex);
                }
                _ = ReadDocumentHistory_async(path);
            }
        }

        private void SetHistoryStatus(string resource)
        {
            _historyStatusTxt.SetResourceReference(TextBlock.TextProperty, resource);
            _historyStatusTxt.IsVisible = true;
        }

        private void ClearOpenDocumentReview()
        {
            if (_reviewPath is null)
            {
                return;
            }

            _reviewPath = null;
            _reviewReadRequest++;
            _historyClearPanel.IsVisible = false;
            _historyClearBtn.IsEnabled = false;
            _historyVersionsList.Items.Clear();
            UpdateSelectedHistoryVersion();
        }

        private void OnHistoryVersionChangedActioned(object? sender, SelectionChangedEventArgs eventArgs)
        {
            if (!_updatingHistoryVersions)
            {
                UpdateSelectedHistoryVersion();
            }
        }

        private void UpdateSelectedHistoryVersion()
        {
            if (_historyVersionsList.SelectedItem is ListBoxItem { Tag: DocumentChange change })
            {
                ShowHistorySections(change, 0);
            }
            else
            {
                _reviewSectionsList.Items.Clear();
                _reviewIndexTitleTxt.Text = string.Empty;
                _reviewDateTxt.Text = string.Empty;
            }
        }

        private void ShowHistorySections(DocumentChange change, int sectionIndex)
        {
            _reviewSectionsList.Items.Clear();
            _reviewIndexTitleTxt.Text = AppText.Format("UiReviewChangedSections", change.Sections.Count);
            AutomationProperties.SetName(_reviewSectionsList, _reviewIndexTitleTxt.Text);
            _reviewDateTxt.Text = AppText.Format("UiHistoryCapturedAt", change.Version.CapturedAt.ToLocalTime());
            var duplicateTitles = change.Sections.GroupBy(GetReviewSectionTitle).Where(group => group.Skip(1).Any())
                .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
            foreach (MarkdownSectionChange section in change.Sections)
            {
                string title = GetReviewSectionTitle(section);
                (string kindKey, string textBrush, string backgroundBrush) = section.Kind switch
                {
                    REVIEW_CHANGE_KIND.ADDED => ("UiReviewAdded", "ReaderChangeAddedText", "ReaderChangeAddedBackground"),
                    REVIEW_CHANGE_KIND.DELETED => ("UiReviewDeleted", "ReaderChangeDeletedText", "ReaderChangeDeletedBackground"),
                    _ => ("UiReviewModified", "ReaderChangeModifiedText", "ReaderChangeModifiedBackground")
                };
                string kind = AppText.Get(kindKey);
                var label = new TextBlock { Text = kind, FontSize = 11, FontWeight = FontWeight.SemiBold };
                label.SetResourceReference(TextBlock.ForegroundProperty, textBrush);
                var badge = new Border
                {
                    Child = label, Padding = new Thickness(5, 1), Margin = new Thickness(8, 0, 0, 0),
                    CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Top
                };
                badge.SetResourceReference(Border.BackgroundProperty, backgroundBrush);
                DockPanel.SetDock(badge, Dock.Right);
                var text = new StackPanel { Children = { new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis } } };
                if (duplicateTitles.Contains(title) && section.ParentTitle is { } parentTitle)
                {
                    var parent = new TextBlock { Text = parentTitle, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
                    parent.SetResourceReference(TextBlock.ForegroundProperty, "ReaderMuted");
                    text.Children.Add(parent);
                }
                var row = new DockPanel { Children = { badge, text } };
                var item = new ListBoxItem { Tag = section, Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch };
                string fullTitle = section.Title ?? title;
                AutomationProperties.SetName(item, $"{fullTitle} · {kind}");
                ToolTip.SetTip(item, fullTitle);
                _reviewSectionsList.Items.Add(item);
            }
            if (change.Sections.Count > 0)
            {
                _reviewSectionsList.SelectedIndex = Math.Clamp(sectionIndex, 0, change.Sections.Count - 1);
            }
        }

        private static string GetReviewSectionTitle(MarkdownSectionChange change)
        {
            return change.HeadingTitle ?? AppText.Get(change.IsWholeDocument ? "UiReviewWholeDocument" : "UiReviewUntitledSection");
        }

        private void OnReviewSectionChangedActioned(object? sender, SelectionChangedEventArgs eventArgs)
        {
            if (_reviewSectionsList.SelectedItem is not ListBoxItem { Tag: MarkdownSectionChange change })
            {
                _reviewParentTxt.IsVisible = false;
                _reviewTitleTxt.IsVisible = false;
                _reviewDiffPanel.IsVisible = false;
                _reviewPreviousTxt.SetLines(Array.Empty<string>(), Array.Empty<bool>());
                _reviewCurrentTxt.SetLines(Array.Empty<string>(), Array.Empty<bool>());
                return;
            }

            _reviewTitleTxt.Text = GetReviewSectionTitle(change);
            _reviewParentTxt.Text = change.ParentTitle;
            _reviewParentTxt.IsVisible = change.ParentTitle is not null;
            ToolTip.SetTip(_reviewParentTxt, change.Title);
            _reviewDiffPanel.IsVisible = true;
            _reviewTitleTxt.IsVisible = true;

            string[] previous = SplitReviewLines(change.PreviousText);
            string[] current = SplitReviewLines(change.CurrentText);
            (bool[] removed, bool[] added) = CompareReviewLines(previous, current);
            SetReviewText(_reviewPreviousTxt, previous, removed, previous: true);
            SetReviewText(_reviewCurrentTxt, current, added, previous: false);
            _reviewPreviousScroll.ScrollToHome();
            _reviewCurrentScroll.ScrollToHome();
        }

        private static string[] SplitReviewLines(string? text)
        {
            return text?.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n') ?? Array.Empty<string>();
        }

        private static (bool[] Removed, bool[] Added) CompareReviewLines(string[] previous, string[] current)
        {
            var removed = new bool[previous.Length];
            var added = new bool[current.Length];
            int start = 0;
            while (start < previous.Length && start < current.Length && previous[start] == current[start])
            {
                start++;
            }

            int oldEnd = previous.Length;
            int newEnd = current.Length;
            while (oldEnd > start && newEnd > start && previous[oldEnd - 1] == current[newEnd - 1])
            {
                oldEnd--;
                newEnd--;
            }

            int oldLength = oldEnd - start;
            int newLength = newEnd - start;
            Array.Fill(removed, true, start, oldLength);
            Array.Fill(added, true, start, newLength);
            // Avoid a large allocation when a section was substantially rewritten.
            if (oldLength == 0 || newLength == 0 || (long)(oldLength + 1) * (newLength + 1) > 1_000_000)
            {
                return (removed, added);
            }

            var commonLengths = new int[oldLength + 1, newLength + 1];
            for (int oldLine = oldLength - 1; oldLine >= 0; oldLine--)
            {
                for (int newLine = newLength - 1; newLine >= 0; newLine--)
                {
                    commonLengths[oldLine, newLine] = previous[start + oldLine] == current[start + newLine]
                        ? 1 + commonLengths[oldLine + 1, newLine]
                        : Math.Max(commonLengths[oldLine + 1, newLine], commonLengths[oldLine, newLine + 1]);
                }
            }

            int oldIndex = 0;
            int newIndex = 0;
            while (oldIndex < oldLength && newIndex < newLength)
            {
                if (previous[start + oldIndex] == current[start + newIndex])
                {
                    removed[start + oldIndex++] = false;
                    added[start + newIndex++] = false;
                }
                else if (commonLengths[oldIndex + 1, newIndex] >= commonLengths[oldIndex, newIndex + 1])
                {
                    oldIndex++;
                }
                else
                {
                    newIndex++;
                }
            }
            return (removed, added);
        }

        private static void SetReviewText(DocumentDiffTextBlock block, string[] lines, bool[] changed, bool previous)
        {
            bool missing = lines.Length == 0;
            block.SetResourceReference(TextBlock.ForegroundProperty, missing ? "ReaderMuted" : "ReaderText");
            block.SetLines(lines, changed, missing ? AppText.Get(previous ? "UiReviewMissingPrevious" : "UiReviewMissingCurrent") : null);
        }

        private void OnShowClearHistoryActioned(object? sender, RoutedEventArgs eventArgs)
        {
            _historyClearPanel.IsVisible = true;
        }

        private void OnCancelClearHistoryActioned(object? sender, RoutedEventArgs eventArgs)
        {
            _historyClearPanel.IsVisible = false;
        }

        private async void OnClearHistoryActioned(object? sender, RoutedEventArgs eventArgs)
        {
            _historyClearPanel.IsVisible = false;
            if (_activeDocumentTab is not { } tab || _reviewPath != tab.Path)
            {
                return;
            }

            try
            {
                _historyClearBtn.IsEnabled = false;
                bool cleared = await CaptureDocumentHistory_async(tab.Path, GetPreviewRoot(tab), LIBRARY_BASELINE_CANCELLATION.Token, reset: true);
                if (!_isClosed && _reviewPath == tab.Path)
                {
                    if (cleared)
                    {
                        await ReadDocumentHistory_async(tab.Path);
                    }
                    else
                    {
                        _historyClearBtn.IsEnabled = true;
                        SetHistoryStatus("UiHistoryClearError");
                    }
                }
            }
            catch (OperationCanceledException) when (_isClosed)
            {
            }
        }
    }
}
