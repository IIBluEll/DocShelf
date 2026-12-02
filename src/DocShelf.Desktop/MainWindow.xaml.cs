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
        private string? _documentPath;
        private string? _readBoundary;
        private PreviewPage? _displayedPage;
        private PreviewPage? _readyPage;
        private ReadingPosition _readingPosition = new();
        private bool _syncingToc;
        private bool _isClosed;

        public MainWindow()
        {
            InitializeComponent();
            PREVIEW = new PreviewHost(_documentWebView);
            PREVIEW.Ready += OnPreviewReadyActioned;
            PREVIEW.Failed += OnPreviewFailedActioned;
            PREVIEW.PositionChanged += OnPositionChangedActioned;
            PREVIEW.LinkActivated += OnLinkActivatedActioned;
            RELOAD_TIMER = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            RELOAD_TIMER.Tick += OnReloadTimerTickActioned;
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

        private Task OpenDocument_async(string path, string? readBoundary = null, string? anchor = null)
        {
            RELOAD_TIMER.Stop();
            _documentPath = Path.GetFullPath(path);
            _readBoundary = readBoundary;
            _readingPosition = new ReadingPosition(Anchor: anchor, JumpToAnchor: anchor is not null);
            _readyPage = null;
            _reloadBtn.IsEnabled = true;
            StartWatching(_documentPath);
            return LoadDocument_async(restorePosition: false);
        }

        private async Task LoadDocument_async(bool restorePosition)
        {
            if (_isClosed || _documentPath is not { } path)
            {
                return;
            }

            _loadCancellation?.Cancel();
            using var request = new CancellationTokenSource();
            _loadCancellation = request;
            CancellationToken token = request.Token;
            string? readBoundary = _readBoundary;
            string allowedRoot = GetWorkspaceFor(path) ?? Path.GetDirectoryName(path)!;
            _documentStatusTxt.Text = $"{Path.GetFileName(path)} · 읽는 중…";

            try
            {
                string markdown = await ReadMarkdown_async(path, readBoundary, token);
                await PREVIEW.EnsureReady_async();
                token.ThrowIfCancellationRequested();

                ReadingPosition position = _readingPosition;
                if (restorePosition && _readyPage?.DocumentPath == path)
                {
                    position = await PREVIEW.GetReadingPosition_async() ?? position;
                }

                PreviewPage page = await Task.Run(() => new PreviewPage(markdown, path, allowedRoot, position), token);
                token.ThrowIfCancellationRequested();

                _readingPosition = position;
                _readyPage = null;
                _displayedPage = page;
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

        private static async Task<string> ReadMarkdown_async(string path, string? allowedRoot, CancellationToken token)
        {
            const int MAX_ATTEMPTS = 5;
            for (int attempt = 1; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    using FileStream stream = LocalDocumentPaths.OpenRead(path, allowedRoot);
                    using var reader = new StreamReader(stream);
                    return await reader.ReadToEndAsync(token);
                }
                catch (IOException) when (attempt < MAX_ATTEMPTS)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(80 * attempt), token);
                }
            }
        }

        private void StartWatching(string path)
        {
            _watcher?.Dispose();
            _watcher = null;
            try
            {
                string directory = Path.GetDirectoryName(path)!;
                if (_readBoundary is { } boundary)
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
                if (!_isClosed && ReferenceEquals(sender, _watcher) && _documentPath is { } path)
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
            if (_watcher is null && _documentPath is { } path)
            {
                StartWatching(path);
            }

            return LoadDocument_async(restorePosition: true);
        }

        private async void OnWindowKeyDownActioned(object sender, KeyEventArgs eventArgs)
        {
            if (eventArgs.Key == Key.F5 && Keyboard.Modifiers == ModifierKeys.None && _documentPath is not null)
            {
                eventArgs.Handled = true;
                await RefreshDocument_async();
            }
        }

        private void OnPreviewReadyActioned(PreviewPage page)
        {
            if (page == _displayedPage && page.DocumentPath == _documentPath)
            {
                _readyPage = page;
                string watchStatus = _watcher is null ? "자동 갱신을 사용할 수 없음" : "자동 갱신 중";
                _documentStatusTxt.Text = $"{page.DocumentPath} · {watchStatus}";
            }
        }

        private void OnPreviewFailedActioned(PreviewPage page)
        {
            if (page == _displayedPage && page.DocumentPath == _documentPath)
            {
                _documentStatusTxt.Text = $"{Path.GetFileName(page.DocumentPath)} · 문서 미리보기를 표시할 수 없습니다.";
            }
        }

        private async void OnLinkActivatedActioned(PreviewPage page, PreviewLink link)
        {
            if (page != _readyPage || page.DocumentPath != _documentPath)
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

            await OpenDocument_async(link.Target, page.AllowedRoot, link.Anchor);
        }

        private void OnPositionChangedActioned(PreviewPage page, ReadingPosition position)
        {
            if (page != _readyPage || _documentPath != page.DocumentPath)
            {
                return;
            }

            _readingPosition = position;
            TocItem? item = page.Headings.FirstOrDefault(heading => heading.Anchor == position.Anchor);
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
            _loadCancellation?.Cancel();
            RELOAD_TIMER.Stop();
            _watcher?.Dispose();
            PREVIEW.Dispose();
            base.OnClosed(eventArgs);
        }
    }
}
