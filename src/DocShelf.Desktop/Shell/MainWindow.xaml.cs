using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DocShelf.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace DocShelf.Desktop
{
    public partial class MainWindow : Window
    {
        private readonly PreviewHost PREVIEW;
        private readonly DispatcherTimer RELOAD_TIMER;
        private FileSystemWatcher? _watcher;
        private CancellationTokenSource? _loadCancellation;
        private string? _pendingFindTerm;
        private PreviewPage? _displayedPage;
        private PreviewPage? _readyPage;
        private bool _syncingToc;
        private bool _isClosed;

        public MainWindow()
        {
            InitializeReaderSettings();
            InitializeComponent();
            PREVIEW = new PreviewHost(_documentWebView);
            PREVIEW.Ready += OnPreviewReadyActioned;
            PREVIEW.Failed += OnPreviewFailedActioned;
            PREVIEW.PositionChanged += OnPositionChangedActioned;
            PREVIEW.LinkActivated += OnLinkActivatedActioned;
            PREVIEW.CodeCopyRequested += OnCopyCodeActioned;
            RELOAD_TIMER = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            RELOAD_TIMER.Tick += OnReloadTimerTickActioned;
            WORKSPACE_REFRESH_TIMER.Tick += OnWorkspaceRefreshTimerActioned;
            _documentTabList.ItemsSource = DOCUMENT_TABS;
            CommandBindings.Add(new CommandBinding(CloseDocumentTabCommand, OnCloseDocumentTabActioned));
            CommandBindings.Add(new CommandBinding(CloseOtherDocumentTabsCommand, OnCloseOtherDocumentTabsActioned));
            CommandBindings.Add(new CommandBinding(MoveDocumentTabLeftCommand, OnMoveDocumentTabLeftActioned));
            CommandBindings.Add(new CommandBinding(MoveDocumentTabRightCommand, OnMoveDocumentTabRightActioned));
            InitializeDocumentLibrary();
            SystemEvents.UserPreferenceChanged += OnSystemPreferenceChangedActioned;
            _documentWebView.ZoomFactorChanged += (_, _) => UpdateDocumentInfo();
            _showTocSidebar = _readerSettings.ShowToc;
            _allDocumentsNav.IsChecked = true;
            UpdateDocumentControls();
            _ = ApplyReaderAppearance_async(_readerSettings);
        }

        private async void OnOpenFileActioned(object sender, RoutedEventArgs eventArgs)
        {
            var picker = new OpenFileDialog
            {
                Title = "Markdown 문서 열기",
                Filter = "Markdown 문서 (*.md;*.markdown)|*.md;*.markdown",
                CheckFileExists = true
            };

            if (picker.ShowDialog(this) == true)
            {
                await OpenDocument_async(picker.FileName);
            }
        }

        private async Task LoadDocument_async(bool restorePosition)
        {
            if (_isClosed || _activeDocumentTab is not { } tab)
            {
                return;
            }

            _loadCancellation?.Cancel();
            using var request = new CancellationTokenSource();
            _loadCancellation = request;
            CancellationToken token = request.Token;
            string path = tab.Path;
            string? readBoundary = tab.ReadBoundary;
            READING_MODE mode = tab.Mode;
            string allowedRoot = GetPreviewRoot(tab);
            UpdateBreadcrumb();
            _documentStatusTxt.Text = $"{Path.GetFileName(path)} · 읽는 중…";

            try
            {
                var (markdown, encodingName) = await ReadMarkdown_async(path, readBoundary, token);
                await PREVIEW.EnsureReady_async();
                token.ThrowIfCancellationRequested();

                ReadingPosition position = tab.Position;
                if (restorePosition && !position.JumpToAnchor && _readyPage?.DocumentPath == path)
                {
                    position = await PREVIEW.GetReadingPosition_async() ?? position;
                }

                DocumentAppearance appearance = GetDocumentAppearance();
                PreviewPage page = await Task.Run(() => new PreviewPage(markdown, path, allowedRoot, position, mode, appearance, encodingName), token);
                token.ThrowIfCancellationRequested();

                tab.Position = position;
                _readyPage = null;
                _displayedPage = page;
                _findDocumentBtn.IsEnabled = false;
                _toggleFavoriteBtn.IsEnabled = false;
                UpdateExportControls();
                UpdateDocumentInfo();
                _syncingToc = true;
                _tocList.ItemsSource = page.Headings;
                _syncingToc = false;
                PREVIEW.Show(page);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or WebView2RuntimeNotFoundException
                or COMException or InvalidOperationException)
            {
                if (!token.IsCancellationRequested)
                {
                    string description = exception.Message;
                    if (exception is FileNotFoundException or DirectoryNotFoundException)
                    {
                        description = _watcher is null
                            ? "파일이 사라졌습니다. 경로가 복구되면 문서 새로고침을 누르세요."
                            : "파일이 사라졌습니다. 파일이 다시 생기면 갱신합니다.";
                    }
                    _documentStatusTxt.Text = $"{Path.GetFileName(path)} · {description}";
                }
            }
            finally
            {
                if (_loadCancellation == request)
                {
                    _loadCancellation = null;
                }
            }
        }

        private static async Task<(string Text, string EncodingName)> ReadMarkdown_async(string path, string? allowedRoot, CancellationToken token)
        {
            const int MAX_ATTEMPTS = 5;
            for (int attempt = 1; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    using FileStream stream = LocalDocumentPaths.OpenRead(path, allowedRoot);
                    using var reader = new StreamReader(stream);
                    string markdown = await reader.ReadToEndAsync(token);
                    return (markdown, reader.CurrentEncoding.WebName.ToUpperInvariant());
                }
                catch (IOException) when (attempt < MAX_ATTEMPTS)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(80 * attempt), token);
                }
            }
        }

        private void OnDocumentDragOverActioned(object sender, DragEventArgs eventArgs)
        {
            eventArgs.Handled = true;
            string? path = GetDroppedPath(eventArgs);
            bool accepted = path is not null && (Directory.Exists(path) ? !_workspaceBusy : LocalDocumentPaths.IsMarkdown(path));
            eventArgs.Effects = accepted ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private async void OnDocumentDropActioned(object sender, DragEventArgs eventArgs)
        {
            eventArgs.Handled = true;
            eventArgs.Effects = DragDropEffects.None;

            if (GetDroppedPath(eventArgs) is not { } path)
            {
                return;
            }

            if (Directory.Exists(path))
            {
                if (!_workspaceBusy)
                {
                    eventArgs.Effects = DragDropEffects.Copy;
                    await AddWorkspaceFolder_async(path);
                }
            }
            else if (LocalDocumentPaths.IsMarkdown(path) && File.Exists(path))
            {
                eventArgs.Effects = DragDropEffects.Copy;
                await OpenDocument_async(path);
            }
        }

        private static string? GetDroppedPath(DragEventArgs eventArgs)
        {
            return (eventArgs.AllowedEffects & DragDropEffects.Copy) != 0
                && eventArgs.Data.GetData(DataFormats.FileDrop, autoConvert: false) is string[] { Length: 1 } paths
                ? paths[0] : null;
        }


        private void StartWatching(string path)
        {
            _watcher?.Dispose();
            _watcher = null;
            if (!_readerSettings.AutoRefresh)
            {
                return;
            }

            try
            {
                string directory = Path.GetDirectoryName(path)!;
                if (_activeDocumentTab?.ReadBoundary is { } boundary)
                {
                    LocalDocumentPaths.EnsureWithinRoot(directory, boundary);
                }

                var watcher = new FileSystemWatcher(directory, Path.GetFileName(path));
                watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime;
                watcher.Changed += OnWatchedFileChangedActioned;
                watcher.Created += OnWatchedFileChangedActioned;
                watcher.Deleted += OnWatchedFileChangedActioned;
                watcher.Renamed += OnWatchedFileChangedActioned;
                watcher.Error += OnWatcherErrorActioned;
                _watcher = watcher;
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or Win32Exception)
            {
                _watcher?.Dispose();
                _watcher = null;
            }
        }

        private void OnWatchedFileChangedActioned(object sender, FileSystemEventArgs eventArgs)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (!_isClosed && ReferenceEquals(sender, _watcher))
                {
                    ScheduleRefresh();
                }
            });
        }

        private void OnWatcherErrorActioned(object sender, ErrorEventArgs eventArgs)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (!_isClosed && ReferenceEquals(sender, _watcher) && CurrentDocumentPath is { } path)
                {
                    StartWatching(path);
                    ScheduleRefresh();
                }
            });
        }

        private void ScheduleRefresh()
        {
            _loadCancellation?.Cancel();
            RELOAD_TIMER.Stop();
            RELOAD_TIMER.Start();
        }

        private async void OnReloadTimerTickActioned(object? sender, EventArgs eventArgs)
        {
            await RefreshDocument_async();
        }

        private async void OnReloadActioned(object sender, RoutedEventArgs eventArgs)
        {
            await RefreshDocument_async();
        }

        private Task RefreshDocument_async()
        {
            RELOAD_TIMER.Stop();
            if (_watcher is null && CurrentDocumentPath is { } path)
            {
                StartWatching(path);
            }

            return LoadDocument_async(restorePosition: true);
        }

        private async void OnFindDocumentActioned(object sender , RoutedEventArgs eventArgs)
        {
            await OpenDocumentFind_async();
        }

        private async Task OpenDocumentFind_async(string findTerm = "")
        {
            if (_isClosed || _readyPage is not { } page || _activeDocumentTab is not { } tab)
            {
                return;
            }

            try
            {
                if (findTerm.Length > 0 && page.Mode == READING_MODE.READING && !await PREVIEW.ContainsRenderedText_async(findTerm))
                {
                    if (!_isClosed && page == _readyPage && tab.Mode == page.Mode)
                    {
                        _pendingFindTerm = findTerm;
                        await ChangeReadingMode_async(tab, READING_MODE.SOURCE);
                    }
                    return;
                }

                if (_isClosed || page != _readyPage || tab.Mode != page.Mode)
                {
                    return;
                }

                await PREVIEW.OpenFindBar_async(findTerm);
            }
            catch ( Exception exception ) when ( exception is InvalidOperationException or COMException or NotImplementedException )
            {
                if ( !_isClosed && page == _readyPage )
                {
                    _documentStatusTxt.Text = "본문 검색창을 열 수 없습니다.";
                }
            }
        }

        private async void OnPreviewReadyActioned(PreviewPage page)
        {
            if (_isClosed || page != _displayedPage || _activeDocumentTab is not { } tab
                || page.DocumentPath != tab.Path || page.Mode != tab.Mode)
            {
                return;
            }

            _readyPage = page;
            tab.HasRendered = true;
            _findDocumentBtn.IsEnabled = true;
            UpdateExportControls();
            UpdateDocumentStatus();
            if (page.Appearance != GetDocumentAppearance())
            {
                _ = ApplyPreviewAppearance_async(page);
            }
            if (_recordRecentOnReady)
            {
                _recordRecentOnReady = false;
                RecordDocumentOpened(tab);
            }
            UpdateDocumentLibraryControls();

            string? findTerm = _pendingFindTerm;
            _pendingFindTerm = null;
            if (findTerm is not null)
            {
                await OpenDocumentFind_async(findTerm);
            }
        }

        private void OnPreviewFailedActioned(PreviewPage page)
        {
            if (page == _displayedPage && page.DocumentPath == CurrentDocumentPath)
            {
                _documentStatusTxt.Text = $"{Path.GetFileName(page.DocumentPath)} · 문서 미리보기를 표시할 수 없습니다.";
            }
        }

        private async void OnLinkActivatedActioned(PreviewPage page, PreviewLink link)
        {
            if (page != _readyPage || _activeDocumentTab is not { } tab || tab.Path != page.DocumentPath)
            {
                return;
            }

            if (link.IsExternal)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(link.Target) { UseShellExecute = true });
                }
                catch (Win32Exception exception)
                {
                    _documentStatusTxt.Text = $"브라우저를 열 수 없습니다. {exception.Message}";
                }

                return;
            }

            if (string.Equals(link.Target, page.DocumentPath, StringComparison.OrdinalIgnoreCase))
            {
                await JumpToHeading_async(link.Anchor ?? string.Empty);
                return;
            }

            string currentRoot = GetPreviewRoot(tab);
            string allowedRoot = LocalDocumentPaths.IsWithin(page.AllowedRoot, currentRoot) ? currentRoot : page.AllowedRoot;
            if (LocalDocumentPaths.IsWithin(allowedRoot, link.Target))
            {
                await OpenDocument_async(link.Target, allowedRoot, link.Anchor);
            }
        }

        private void OnPositionChangedActioned(PreviewPage page, ReadingPosition position)
        {
            if (page != _readyPage || _activeDocumentTab is not { } tab || tab.Path != page.DocumentPath)
            {
                return;
            }

            tab.Position = position;
            string? anchor = position.SourceIsActive ? position.SourceAnchor : position.Anchor;
            TocItem? item = page.Headings.FirstOrDefault(heading => heading.Anchor == anchor);
            if (!ReferenceEquals(_tocList.SelectedItem, item))
            {
                _syncingToc = true;
                _tocList.SelectedItem = item;
                if (item is not null)
                {
                    _tocList.ScrollIntoView(item);
                }
                _syncingToc = false;
            }
        }

        private async void OnTocSelectionChangedActioned(object sender, SelectionChangedEventArgs eventArgs)
        {
            if (!_syncingToc && _tocList.SelectedItem is TocItem item)
            {
                await JumpToHeading_async(item.Anchor);
            }
        }

        private async void OnTocMouseDownActioned(object sender, MouseButtonEventArgs eventArgs)
        {
            if (eventArgs.OriginalSource is DependencyObject element
                && ItemsControl.ContainerFromElement(_tocList, element) is ListBoxItem { IsSelected: true, DataContext: TocItem item })
            {
                await JumpToHeading_async(item.Anchor);
            }
        }

        private async Task JumpToHeading_async(string anchor)
        {
            if (_readyPage is null)
            {
                return;
            }

            try
            {
                await PREVIEW.JumpToHeading_async(anchor);
            }
            catch (Exception exception) when (exception is InvalidOperationException or COMException)
            {
                if (!_isClosed)
                {
                    _documentStatusTxt.Text = "목차로 이동하지 못했습니다.";
                }
            }
        }

        protected override void OnClosed(EventArgs eventArgs)
        {
            _isClosed = true;
            SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChangedActioned;
            _documentExportCancellation?.Cancel();
            _workspaceSearchCancellation?.Cancel();
            StopWorkspaceWatchers();
            _loadCancellation?.Cancel();
            RELOAD_TIMER.Stop();
            _watcher?.Dispose();
            RememberDocumentReadingPosition(_activeDocumentTab);
            SaveDocumentLibrary();
            SaveDocumentSession();
            PREVIEW.Dispose();
            base.OnClosed(eventArgs);
        }
    }
}
