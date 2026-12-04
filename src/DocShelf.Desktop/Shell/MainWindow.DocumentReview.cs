using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
        private DocumentReview? _availableReview;
        private DocumentReview? _openReview;
        private string? _requestedReviewPath;
        private Task _pendingBaselineUpdate = Task.CompletedTask;
        private int _reviewReadRequest;

        private sealed record DocumentReview(PreviewPage Page, DocumentReviewBaseline Baseline, IReadOnlyList<MarkdownSectionChange> Changes);

        private bool IsDocumentReviewOpen => _openReview is not null;

        private void ResetDocumentReview(string? nextPath)
        {
            _reviewReadRequest++;
            _availableReview = null;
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
                if (LocalDocumentPaths.IsPlainText(path))
                {
                    continue;
                }

                try
                {
                    if (REVIEW_STORE.Exists(path))
                    {
                        continue;
                    }

                    var (text, _) = await ReadDocumentText_async(path, workspaceRoot, token);
                    token.ThrowIfCancellationRequested();
                    REVIEW_STORE.TryCreate(path, new DocumentReviewBaseline(text, DateTimeOffset.UtcNow));
                }
                catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
                {
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    Trace.TraceWarning("Could not capture an initial document comparison baseline: {0}", exception.Message);
                }
            }
        }

        private async Task ReadDocumentReview_async(PreviewPage page)
        {
            int request = ++_reviewReadRequest;
            DocumentReview? review = null;
            string? error = null;
            try
            {
                if (!page.IsPlainText && !IsQuickStartDocument(page.DocumentPath))
                {
                    await _pendingBaselineUpdate;
                    review = await Task.Run<DocumentReview?>(() =>
                    {
                        DocumentReviewBaseline? baseline = REVIEW_STORE.Load(page.DocumentPath);
                        if (baseline is null)
                        {
                            var initial = new DocumentReviewBaseline(page.SourceText, DateTimeOffset.UtcNow);
                            if (REVIEW_STORE.TryCreate(page.DocumentPath, initial))
                            {
                                return null;
                            }
                            baseline = REVIEW_STORE.Load(page.DocumentPath);
                            if (baseline is null)
                            {
                                return null;
                            }
                        }

                        IReadOnlyList<MarkdownSectionChange> changes = MarkdownReview.Compare(baseline.Text, page.SourceText, page.Headings);
                        return new DocumentReview(page, baseline, changes);
                    });
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                error = AppText.Format("UiReviewBaselineLoadError", exception.Message);
            }

            if (_isClosed || page != _readyPage || request != _reviewReadRequest)
            {
                return;
            }

            _availableReview = review;
            if (string.Equals(_requestedReviewPath, page.DocumentPath, StringComparison.OrdinalIgnoreCase))
            {
                _requestedReviewPath = null;
                if (review is not null && review.Changes.Count > 0 && !IsSettingsOrSupportOpen)
                {
                    ShowDocumentReview(review);
                }
            }

            UpdateDocumentReviewControls();
            if (error is not null)
            {
                SetDocumentStatus(error);
            }
        }

        private void UpdateDocumentReviewControls()
        {
            bool showReader = !IsSettingsOrSupportOpen && _activeDocumentTab is not null;
            bool showReview = showReader && IsDocumentReviewOpen;
            DocumentReview? available = _availableReview?.Page == _readyPage ? _availableReview : null;
            _documentReviewPanel.IsVisible = showReview;
            _documentReviewIndex.IsVisible = showReview;
            _documentOutlinePanel.IsVisible = !showReview;
            _documentReadingActions.IsVisible = !showReview;
            _documentWebView.IsVisible = showReader && !showReview;
            _documentReviewBtn.IsVisible = showReader && (showReview || available?.Changes.Count > 0);
            _documentReviewBtn.Content = showReview ? AppText.Get("UiReviewBackToDocument")
                : AppText.Format("UiReviewChanges", available?.Changes.Count ?? 0);
            UpdateDocumentEditControls();
        }

        private async void OnDocumentReviewActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (IsDocumentReviewOpen)
            {
                ClearOpenDocumentReview();
                UpdateDocumentControls();
                await RefreshDocument_async();
            }
            else if (_availableReview is { } review && review.Page == _readyPage && review.Changes.Count > 0)
            {
                ShowDocumentReview(review);
            }
        }

        private void ShowDocumentReview(DocumentReview review)
        {
            RELOAD_TIMER.Stop();
            _loadCancellation?.Cancel();
            _documentExportCancellation?.Cancel();
            ClearOpenDocumentReview();
            _availableReview = null;
            _openReview = review;
            UpdateOpenReviewText();
            UpdateDocumentControls();
            _reviewSectionsList.Focus();
            _pendingBaselineUpdate = SaveConfirmedVersion_async(review);
        }

        private void UpdateOpenReviewText()
        {
            if (_openReview is not { } review)
            {
                return;
            }

            int selected = _reviewSectionsList.SelectedIndex;
            _reviewIndexTitleTxt.Text = AppText.Format("UiReviewChangedSections", review.Changes.Count);
            AutomationProperties.SetName(_reviewSectionsList, _reviewIndexTitleTxt.Text);
            _reviewDateTxt.Text = AppText.Format("UiReviewLastChecked", review.Baseline.ReviewedAt.ToLocalTime());
            _reviewSectionsList.Items.Clear();
            foreach (MarkdownSectionChange change in review.Changes)
            {
                _reviewSectionsList.Items.Add(CreateReviewSectionItem(change));
            }
            _reviewSectionsList.SelectedIndex = Math.Max(selected, 0);
        }

        private void ClearOpenDocumentReview()
        {
            if (_openReview is null)
            {
                return;
            }

            _openReview = null;
            _reviewSectionsList.Items.Clear();
            _reviewPreviousTxt.Inlines?.Clear();
            _reviewCurrentTxt.Inlines?.Clear();
        }

        private static ListBoxItem CreateReviewSectionItem(MarkdownSectionChange change)
        {
            (string kindKey, string brushKey) = change.Kind switch
            {
                REVIEW_CHANGE_KIND.ADDED => ("UiReviewAdded", "ReaderSuccess"),
                REVIEW_CHANGE_KIND.DELETED => ("UiReviewDeleted", "ReaderError"),
                _ => ("UiReviewModified", "ReaderAccent")
            };
            string title = GetReviewSectionTitle(change);
            var kindTxt = new TextBlock
            {
                FontSize = 11, FontWeight = FontWeight.SemiBold, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
            };
            kindTxt.SetResourceReference(TextBlock.TextProperty, kindKey);
            kindTxt.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            DockPanel.SetDock(kindTxt, Dock.Right);
            var row = new DockPanel();
            row.Children.Add(kindTxt);
            row.Children.Add(new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis });
            var item = new ListBoxItem { Content = row, Tag = change, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(7, 6) };
            AutomationProperties.SetName(item, $"{title} · {AppText.Get(kindKey)}");
            ToolTip.SetTip(item, title);
            return item;
        }

        private static string GetReviewSectionTitle(MarkdownSectionChange change)
        {
            return change.Title ?? AppText.Get(change.IsWholeDocument ? "UiReviewWholeDocument" : "UiReviewUntitledSection");
        }

        private void OnReviewSectionChangedActioned(object sender, SelectionChangedEventArgs eventArgs)
        {
            if (_reviewSectionsList.SelectedItem is not ListBoxItem { Tag: MarkdownSectionChange change })
            {
                return;
            }

            _reviewTitleTxt.Text = GetReviewSectionTitle(change);
            string previous = change.PreviousText ?? string.Empty;
            string current = change.CurrentText ?? string.Empty;
            (int prefix, int suffix) = GetIdenticalReviewEdges(previous, current);
            SetReviewText(_reviewPreviousTxt, change.PreviousText, prefix, suffix, previous: true);
            SetReviewText(_reviewCurrentTxt, change.CurrentText, prefix, suffix, previous: false);
            _reviewPreviousScroll.ScrollToHome();
            _reviewCurrentScroll.ScrollToHome();
        }

        private static (int Prefix, int Suffix) GetIdenticalReviewEdges(string previous, string current)
        {
            int limit = Math.Min(previous.Length, current.Length);
            int prefix = 0;
            while (prefix < limit && previous[prefix] == current[prefix])
            {
                prefix++;
            }
            if (prefix > 0 && char.IsHighSurrogate(previous[prefix - 1]))
            {
                prefix--;
            }

            int suffix = 0;
            while (suffix < limit - prefix && previous[^(suffix + 1)] == current[^(suffix + 1)])
            {
                suffix++;
            }
            if (suffix > 0 && char.IsLowSurrogate(previous[^suffix]))
            {
                suffix--;
            }

            return (prefix, suffix);
        }

        private static void SetReviewText(SelectableTextBlock block, string? text, int prefix, int suffix, bool previous)
        {
            block.ClearSelection();
            var inlines = new InlineCollection();
            if (text is null)
            {
                var missing = new Run(AppText.Get(previous ? "UiReviewMissingPrevious" : "UiReviewMissingCurrent"));
                missing.SetResourceReference(TextElement.ForegroundProperty, "ReaderMuted");
                inlines.Add(missing);
                block.Inlines = inlines;
                return;
            }

            if (prefix > 0)
            {
                inlines.Add(new Run(text[..prefix]));
            }
            if (prefix + suffix < text.Length)
            {
                var changed = new Run(text[prefix..(text.Length - suffix)])
                {
                    TextDecorations = previous ? TextDecorations.Strikethrough : TextDecorations.Underline
                };
                changed.SetResourceReference(TextElement.ForegroundProperty, previous ? "ReaderError" : "ReaderSuccess");
                inlines.Add(changed);
            }
            if (suffix > 0)
            {
                inlines.Add(new Run(text[^suffix..]));
            }
            block.Inlines = inlines;
        }

        private async Task SaveConfirmedVersion_async(DocumentReview review)
        {
            string path = review.Page.DocumentPath;
            try
            {
                var baseline = new DocumentReviewBaseline(review.Page.SourceText, DateTimeOffset.UtcNow);
                await Task.Run(() => REVIEW_STORE.SaveConfirmedVersion(path, baseline, review.Baseline));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                if (!_isClosed && string.Equals(CurrentDocumentPath, path, StringComparison.OrdinalIgnoreCase))
                {
                    SetDocumentStatus(AppText.Format("UiReviewBaselineSaveError", exception.Message));
                }
            }
        }
    }
}
