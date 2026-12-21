using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Platform.Storage;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using DocShelf.Core;

namespace DocShelf.Desktop
{
    public partial class MainWindow : Window
    {
        private readonly PreviewHost PREVIEW;
        private readonly DispatcherTimer RELOAD_TIMER;
        private FileSystemWatcher? _watcher;
        private CancellationTokenSource? _loadCancellation;
        private string? _pendingFindTerm;
        private WorkspaceTextMatch? _pendingWorkspaceMatch;
        private SectionReference? _pendingSection;
        private PreviewPage? _displayedPage;
        private PreviewPage? _readyPage;
        private WindowState _lastVisibleWindowState = WindowState.Maximized;
        private bool _isClosed;

        public MainWindow()
        {
            InitializeReaderSettings();
            InitializeComponent();
            ClosingBehavior = WindowClosingBehavior.OwnerAndChildWindows;
            PropertyChanged += (_, args) =>
            {
                if (args.Property == WindowStateProperty)
                {
                    if (WindowState != WindowState.Minimized)
                    {
                        _lastVisibleWindowState = WindowState;
                    }
                    UpdateMaximizeButton();
                }
            };
            UpdateMaximizeButton();
            PREVIEW = new PreviewHost(_documentWebView);
            PREVIEW.Ready += OnPreviewReadyActioned;
            PREVIEW.Failed += OnPreviewFailedActioned;
            PREVIEW.PositionChanged += OnPositionChangedActioned;
            PREVIEW.LinkActivated += OnLinkActivatedActioned;
            PREVIEW.CodeCopyRequested += OnCopyCodeActioned;
            PREVIEW.ShortcutPressed += OnPreviewShortcutActioned;
            RELOAD_TIMER = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            RELOAD_TIMER.Tick += OnReloadTimerTickActioned;
            InitializeDocumentUpdates();
            _documentTabList.ItemsSource = DOCUMENT_TABS;
            InitializeDocumentLibrary();
            AddHandler(KeyDownEvent, OnWindowKeyDownActioned, RoutingStrategies.Tunnel);
            _tocTree.AddHandler(PointerReleasedEvent, OnTocMouseUpActioned, RoutingStrategies.Tunnel);
            _workspaceSearchScope.SelectionChanged += OnWorkspaceSearchScopeChangedActioned;
            RegisterDropTarget(_workspaceSidebar, OnDocumentDragOverActioned, OnDocumentDropActioned);
            RegisterDropTarget(_readerLayout, OnDocumentDragOverActioned, OnDocumentDropActioned);
            RegisterDropTarget(_homeDropBtn, OnHomeDragOverActioned, OnHomeDropActioned);
            _homeDropBtn.AddHandler(DragDrop.DragLeaveEvent, OnHomeDragLeaveActioned);
            RegisterTabStripHandlers();
            Application.Current!.ActualThemeVariantChanged += OnSystemPreferenceChangedActioned;
            _showTocSidebar = _readerSettings.ShowToc;
            UpdateDocumentControls();
            UpdateHomeDocumentLists();
            _ = ApplyReaderAppearance_async(_readerSettings);
        }

        private static void RegisterDropTarget(Control target, EventHandler<DragEventArgs> dragOver, EventHandler<DragEventArgs> drop)
        {
            DragDrop.SetAllowDrop(target, true);
            target.AddHandler(DragDrop.DragOverEvent, dragOver);
            target.AddHandler(DragDrop.DropEvent, drop);
        }

        internal async Task OpenActivatedDocument_async(string path)
        {
            await _startupCompleted.Task;
            if (!_isClosed && LocalDocumentPaths.IsSupportedDocument(path))
            {
                if (WindowState == WindowState.Minimized)
                {
                    WindowState = _lastVisibleWindowState;
                }
                Activate();
                await OpenDocument_async(path);
            }
        }

        private async void OnOpenFileActioned(object sender, RoutedEventArgs eventArgs)
        {
            await OpenFilePicker_async();
        }

        private async Task OpenFilePicker_async()
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = AppText.Get("UiOpenDocument"),
                FileTypeFilter = new[] { new FilePickerFileType("Markdown / Text")
                    { Patterns = new[] { "*.md", "*.markdown", "*.txt" } } }
            });
            if (files.FirstOrDefault()?.TryGetLocalPath() is { } path)
            {
                await OpenDocument_async(path);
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
            long? documentUpdateRevision = GetDocumentUpdateRevision(path);
            string? readBoundary = tab.ReadBoundary;
            READING_MODE mode = tab.Mode;
            string allowedRoot = GetPreviewRoot(tab);
            UpdateBreadcrumb();
            SetDocumentStatus(AppText.Format("UiReadingFile", Path.GetFileName(path)));

            try
            {
                var (text, encodingName) = await ReadDocumentText_async(path, readBoundary, token);
                token.ThrowIfCancellationRequested();

                ReadingPosition position = tab.Position;
                if (restorePosition && !position.JumpToAnchor && _readyPage?.DocumentPath == path)
                {
                    position = await PREVIEW.GetReadingPosition_async() ?? position;
                }

                DocumentAppearance appearance = GetDocumentAppearance();
                PreviewPage page = await Task.Run(() => new PreviewPage(text, path, allowedRoot, position, mode, appearance, encodingName, documentUpdateRevision), token);
                token.ThrowIfCancellationRequested();

                tab.Position = position;
                _readyPage = null;
                _displayedPage = page;
                _findDocumentBtn.IsEnabled = false;
                _toggleFavoriteBtn.IsEnabled = false;
                UpdateDocumentReviewControls();
                UpdateExportControls();
                UpdateDocumentInfo();
                SetDocumentOutline(page);
                await PREVIEW.Show_async(page, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                or COMException or InvalidOperationException)
            {
                if (!token.IsCancellationRequested)
                {
                    _requestedReviewPath = null;
                    if (exception is FileNotFoundException or DirectoryNotFoundException)
                    {
                        if (_recordRecentOnReady)
                        {
                            await ShowMissingDocument_async(path);
                        }
                        else
                        {
                            await RemoveMissingDocuments_async(path);
                        }
                    }
                    else
                    {
                        SetDocumentStatus($"{Path.GetFileName(path)} · {exception.Message}");
                    }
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

        private static async Task<(string Text, string EncodingName)> ReadDocumentText_async(string path, string? allowedRoot, CancellationToken token)
        {
            const int MAX_ATTEMPTS = 5;
            for (int attempt = 1; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    using FileStream stream = LocalDocumentPaths.OpenRead(path, allowedRoot);
                    using var reader = new StreamReader(stream);
                    string text = await reader.ReadToEndAsync(token);
                    return (text, reader.CurrentEncoding.WebName.ToUpperInvariant());
                }
                catch (IOException) when (attempt < MAX_ATTEMPTS)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(80 * attempt), token);
                }
            }
        }

        private void OnDocumentDragOverActioned(object? sender, DragEventArgs eventArgs)
        {
            eventArgs.Handled = true;
            string? path = GetDroppedPath(eventArgs);
            bool accepted = path is not null && (Directory.Exists(path) ? !_workspaceBusy : LocalDocumentPaths.IsSupportedDocument(path));
            eventArgs.DragEffects = accepted ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private async void OnDocumentDropActioned(object? sender, DragEventArgs eventArgs)
        {
            eventArgs.Handled = true;
            eventArgs.DragEffects = DragDropEffects.None;

            if (GetDroppedPath(eventArgs) is not { } path)
            {
                return;
            }

            if (Directory.Exists(path))
            {
                if (!_workspaceBusy)
                {
                    eventArgs.DragEffects = DragDropEffects.Copy;
                    await AddWorkspaceFolder_async(path, chooseName: false);
                }
            }
            else if (LocalDocumentPaths.IsSupportedDocument(path))
            {
                eventArgs.DragEffects = DragDropEffects.Copy;
                await OpenDocument_async(path);
            }
        }

        private static string? GetDroppedPath(DragEventArgs eventArgs)
        {
            return eventArgs.DataTransfer.TryGetFiles() is { Length: 1 } files ? files[0].TryGetLocalPath() : null;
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
            Dispatcher.UIThread.Post(() =>
            {
                if (!_isClosed && ReferenceEquals(sender, _watcher))
                {
                    if (_activeDocumentTab is { } tab && eventArgs.ChangeType != WatcherChangeTypes.Deleted)
                    {
                        if (_pinnedDocumentTab == tab)
                        {
                            _pinnedDocumentDirty = true;
                        }
                        _ = QueueDocumentHistory_async(tab.Path, GetPreviewRoot(tab));
                    }
                    ScheduleRefresh();
                }
            });
        }

        private void OnWatcherErrorActioned(object sender, ErrorEventArgs eventArgs)
        {
            Dispatcher.UIThread.Post(() =>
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
            if (IsDocumentReviewOpen)
            {
                return;
            }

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
            if (CurrentDocumentPath is { } path && IsDocumentMissing(path))
            {
                await ShowMissingDocument_async(path);
                return;
            }
            await RefreshDocument_async(checkHistory: true);
        }

        private Task RefreshDocument_async(bool checkHistory = false)
        {
            RELOAD_TIMER.Stop();
            if (IsDocumentReviewOpen)
            {
                return Task.CompletedTask;
            }

            if (_watcher is null && CurrentDocumentPath is { } path)
            {
                StartWatching(path);
            }
            if (checkHistory && _activeDocumentTab is { } tab)
            {
                _ = CheckDocumentHistory_async(tab, recovered: true);
                _ = LoadPinnedDocument_async();
            }

            return LoadDocument_async(restorePosition: true);
        }

        private async void OnFindDocumentActioned(object sender , RoutedEventArgs eventArgs)
        {
            await OpenDocumentFind_async();
        }

        private async Task OpenDocumentFind_async(string findTerm = "")
        {
            if (_isClosed || IsSettingsOrSupportOpen || IsDocumentReviewOpen || _readyPage is not { } page || _activeDocumentTab is not { } tab)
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
                    SetDocumentStatus(AppText.Get("UiOpenFindError"));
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
            ConfirmVisibleDocumentUpdate();
            UpdateDocumentEditControls();
            UpdateOutlineSelection(tab.Position);
            _findDocumentBtn.IsEnabled = !IsSettingsOrSupportOpen && !IsDocumentReviewOpen;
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
            UpdateDocumentReviewControls();
            if (string.Equals(_requestedReviewPath, page.DocumentPath, StringComparison.OrdinalIgnoreCase))
            {
                _requestedReviewPath = null;
                if (SupportsDocumentHistory(page.DocumentPath) && !IsSettingsOrSupportOpen)
                {
                    _ = ShowDocumentHistory_async(page.DocumentPath);
                    return;
                }
            }

            string? findTerm = _pendingFindTerm;
            _pendingFindTerm = null;
            WorkspaceTextMatch? workspaceMatch = _pendingWorkspaceMatch;
            _pendingWorkspaceMatch = null;
            SectionReference? section = _pendingSection;
            _pendingSection = null;
            if (section is not null)
            {
                await JumpToSection_async(page, section);
            }
            else if (workspaceMatch is { } match && page.Mode == READING_MODE.SOURCE)
            {
                try
                {
                    await PREVIEW.JumpToSourceMatch_async(page, match.Line, match.Column, match.Query);
                }
                catch (Exception exception) when (exception is InvalidOperationException or COMException or NotImplementedException)
                {
                    if (page == _readyPage)
                    {
                        SetDocumentStatus(AppText.Get("UiOpenFindError"));
                    }
                }
            }
            else if (findTerm is not null)
            {
                await OpenDocumentFind_async(findTerm);
            }
        }

        private void OnPreviewFailedActioned(PreviewPage page)
        {
            if (page == _displayedPage && page.DocumentPath == CurrentDocumentPath)
            {
                _requestedReviewPath = null;
                SetDocumentStatus(AppText.Format("UiPreviewError", Path.GetFileName(page.DocumentPath)));
            }
        }

        private async void OnLinkActivatedActioned(PreviewPage page, PreviewLink link)
        {
            if (IsDocumentReviewOpen || page != _readyPage || _activeDocumentTab is not { } tab || tab.Path != page.DocumentPath)
            {
                return;
            }

            await OpenPreviewLink_async(page, link, tab, PREVIEW);
        }

        private async Task OpenPreviewLink_async(PreviewPage page, PreviewLink link, DocumentTab tab, PreviewHost preview)
        {
            if (link.IsExternal)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(link.Target) { UseShellExecute = true });
                }
                catch (Win32Exception exception)
                {
                    SetDocumentStatus(AppText.Format("UiOpenBrowserError", exception.Message));
                }

                return;
            }

            if (string.Equals(link.Target, page.DocumentPath, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await preview.JumpToHeading_async(link.Anchor ?? string.Empty);
                }
                catch (Exception exception) when (exception is InvalidOperationException or COMException)
                {
                    if (!_isClosed)
                    {
                        SetDocumentStatus(AppText.Get("UiJumpToHeadingError"));
                    }
                }
                return;
            }

            string currentRoot = GetPreviewRoot(tab);
            string allowedRoot = LocalDocumentPaths.IsWithin(page.AllowedRoot, currentRoot) ? currentRoot : page.AllowedRoot;
            if (LocalDocumentPaths.IsWithin(allowedRoot, link.Target))
            {
                await OpenDocument_async(link.Target, allowedRoot, link.Anchor);
            }
        }

        private void OnPositionChangedActioned(PreviewPage page, ReadingPosition position, double pixelRatio)
        {
            if (IsDocumentReviewOpen || page != _readyPage || _activeDocumentTab is not { } tab || tab.Path != page.DocumentPath)
            {
                return;
            }

            if (double.IsFinite(pixelRatio) && pixelRatio > 0 && Math.Abs(pixelRatio / RenderScaling - _previewZoom) >= 0.005)
            {
                _previewZoom = pixelRatio / RenderScaling;
                UpdateDocumentInfo();
            }

            tab.Position = position;
            UpdateOutlineSelection(position);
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
                    SetDocumentStatus(AppText.Get("UiJumpToHeadingError"));
                }
            }
        }

        protected override void OnClosed(EventArgs eventArgs)
        {
            _isClosed = true;
            Application.Current!.ActualThemeVariantChanged -= OnSystemPreferenceChangedActioned;
            _documentExportCancellation?.Cancel();
            _workspaceSearchCancellation?.Cancel();
            _workspaceScanCancellation?.Cancel();
            LIBRARY_BASELINE_CANCELLATION.Cancel();
            LIBRARY_BASELINE_CANCELLATION.Dispose();
            _loadCancellation?.Cancel();
            RELOAD_TIMER.Stop();
            _watcher?.Dispose();
            DOCUMENT_UPDATE_TIMER.Stop();
            DOCUMENT_UPDATE_NOTICE_TIMER.Stop();
            SynchronizeDocumentUpdateWatchers();
            RememberDocumentReadingPosition(_activeDocumentTab);
            SaveDocumentLibrary();
            SaveDocumentSession();
            UnpinDocument();
            PREVIEW.Dispose();
            base.OnClosed(eventArgs);
        }
    }
}
