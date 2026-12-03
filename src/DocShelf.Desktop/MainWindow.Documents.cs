using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const int CLOSED_TAB_LIMIT = 20;
        public static RoutedCommand CloseDocumentTabCommand { get; } = new(nameof(CloseDocumentTabCommand), typeof(MainWindow));
        public static RoutedCommand CloseOtherDocumentTabsCommand { get; } = new(nameof(CloseOtherDocumentTabsCommand), typeof(MainWindow));
        public static RoutedCommand MoveDocumentTabLeftCommand { get; } = new(nameof(MoveDocumentTabLeftCommand), typeof(MainWindow));
        public static RoutedCommand MoveDocumentTabRightCommand { get; } = new(nameof(MoveDocumentTabRightCommand), typeof(MainWindow));

        private readonly ObservableCollection<DocumentTab> DOCUMENT_TABS = new();
        private readonly List<(DocumentTab Tab, int Index)> CLOSED_DOCUMENT_TABS = new();
        private readonly DocumentSessionStore SESSION_STORE = new();
        private DocumentTab? _activeDocumentTab;
        private bool _syncingDocumentControls;
        private bool _sessionLoaded;

        private string? CurrentDocumentPath => _activeDocumentTab?.Path;

        private Task OpenDocument_async(string path, string? readBoundary = null, string? anchor = null, string? findTerm = null,
            ReadingPosition? savedPosition = null, READING_MODE mode = READING_MODE.READING)
        {
            if (_isClosed)
            {
                return Task.CompletedTask;
            }

            string fullPath = Path.GetFullPath(path);
            DocumentTab? tab = FindDocumentTab(fullPath);
            if (tab is null)
            {
                tab = new DocumentTab(fullPath, readBoundary) { Mode = mode, Position = savedPosition ?? new ReadingPosition() };
                DOCUMENT_TABS.Add(tab);
            }
            else
            {
                tab.ReadBoundary = readBoundary;
            }

            if (anchor is not null)
            {
                tab.Position = tab.Position with { Anchor = anchor, JumpToAnchor = true };
            }

            return ActivateDocumentTab_async(tab, findTerm);
        }

        private DocumentTab? FindDocumentTab(string? path)
        {
            return DOCUMENT_TABS.FirstOrDefault(tab => string.Equals(tab.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        private string GetPreviewRoot(DocumentTab tab)
        {
            string root = GetWorkspaceFor(tab.Path) ?? Path.GetDirectoryName(tab.Path)!;
            return tab.ReadBoundary is { } boundary && LocalDocumentPaths.IsWithin(root, boundary) ? boundary : root;
        }

        private Task ActivateDocumentTab_async(DocumentTab tab, string? findTerm = null)
        {
            RELOAD_TIMER.Stop();
            bool switchingTabs = _activeDocumentTab is not null && _activeDocumentTab != tab;
            if (switchingTabs)
            {
                RememberDocumentReadingPosition(_activeDocumentTab);
                PREVIEW.Clear();
            }

            _activeDocumentTab = tab;
            _recordRecentOnReady = true;
            _pendingFindTerm = findTerm;
            _displayedPage = null;
            _readyPage = null;
            _findDocumentBtn.IsEnabled = false;
            _tocList.ItemsSource = null;
            UpdateDocumentControls();
            UpdateDocumentLibraryControls();
            StartWatching(tab.Path);
            return LoadDocument_async(restorePosition: false);
        }

        private void UpdateDocumentControls()
        {
            _syncingDocumentControls = true;
            _documentTabList.SelectedItem = _activeDocumentTab;
            _readingModeDrop.SelectedIndex = _activeDocumentTab is { } tab ? (int)tab.Mode : -1;
            _syncingDocumentControls = false;

            bool hasDocument = _activeDocumentTab is not null;
            _readingModeDrop.IsEnabled = hasDocument;
            _reloadBtn.IsEnabled = hasDocument;
            _documentBar.Visibility = DOCUMENT_TABS.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _documentWebView.Visibility = hasDocument ? Visibility.Visible : Visibility.Collapsed;
            _welcomePanel.Visibility = hasDocument ? Visibility.Collapsed : Visibility.Visible;
            _toggleSourceBtn.Content = _activeDocumentTab?.Mode == READING_MODE.SOURCE ? "▤  읽기 보기" : "▤  원본 보기";
            UpdateTocVisibility();
            UpdateDocumentStatus();
            UpdateExportControls();
            UpdateBreadcrumb();
            if (_activeDocumentTab is { } activeTab)
            {
                _documentTabList.ScrollIntoView(activeTab);
            }
        }

        private void UpdateBreadcrumb()
        {
            _breadcrumbTxt.Visibility = CurrentDocumentPath is null ? Visibility.Collapsed : Visibility.Visible;
            if (CurrentDocumentPath is not { } path)
            {
                _breadcrumbTxt.Text = string.Empty;
                return;
            }

            string crumb = GetWorkspaceFor(path) is { } root
                ? $"{Path.GetFileName(root)}\\{Path.GetRelativePath(root, path)}" : path;
            _breadcrumbTxt.Text = crumb.Replace("\\", " / ", StringComparison.Ordinal);
            _breadcrumbTxt.ToolTip = path;
        }

        private async void OnDocumentTabSelectionChangedActioned(object sender, SelectionChangedEventArgs eventArgs)
        {
            if (!_syncingDocumentControls && _documentTabList.SelectedItem is DocumentTab tab && tab != _activeDocumentTab)
            {
                await ActivateDocumentTab_async(tab);
            }
        }

        private async void OnReadingModeChangedActioned(object sender, SelectionChangedEventArgs eventArgs)
        {
            if (!_syncingDocumentControls && _activeDocumentTab is { } tab && _readingModeDrop.SelectedIndex >= 0)
            {
                await ChangeReadingMode_async(tab, (READING_MODE)_readingModeDrop.SelectedIndex);
            }
        }

        private Task ChangeReadingMode_async(DocumentTab tab, READING_MODE mode)
        {
            if (tab.Mode == mode)
            {
                return Task.CompletedTask;
            }

            tab.Mode = mode;
            UpdateDocumentControls();
            return RefreshDocument_async();
        }

        private async void OnCloseDocumentTabActioned(object sender, ExecutedRoutedEventArgs eventArgs)
        {
            if (eventArgs.Parameter is DocumentTab tab)
            {
                await CloseDocumentTab_async(tab);
            }
        }

        private Task CloseActiveDocumentTab_async()
        {
            return _activeDocumentTab is { } tab ? CloseDocumentTab_async(tab) : Task.CompletedTask;
        }

        private async Task CloseDocumentTab_async(DocumentTab tab)
        {
            int index = DOCUMENT_TABS.IndexOf(tab);
            if (index < 0)
            {
                return;
            }

            bool wasActive = tab == _activeDocumentTab;
            RememberClosedTab(tab, index);
            _syncingDocumentControls = true;
            DOCUMENT_TABS.RemoveAt(index);
            _syncingDocumentControls = false;

            if (!wasActive)
            {
                UpdateDocumentControls();
            }
            else if (DOCUMENT_TABS.Count > 0)
            {
                await ActivateDocumentTab_async(DOCUMENT_TABS[Math.Min(index, DOCUMENT_TABS.Count - 1)]);
            }
            else
            {
                ClearActiveDocument();
            }
        }

        private async void OnCloseOtherDocumentTabsActioned(object sender, ExecutedRoutedEventArgs eventArgs)
        {
            if (eventArgs.Parameter is not DocumentTab tab || !DOCUMENT_TABS.Contains(tab))
            {
                return;
            }

            _syncingDocumentControls = true;
            for (int index = DOCUMENT_TABS.Count - 1; index >= 0; index--)
            {
                if (DOCUMENT_TABS[index] != tab)
                {
                    RememberClosedTab(DOCUMENT_TABS[index], index);
                    DOCUMENT_TABS.RemoveAt(index);
                }
            }
            _syncingDocumentControls = false;

            if (_activeDocumentTab != tab)
            {
                await ActivateDocumentTab_async(tab);
            }
            else
            {
                UpdateDocumentControls();
            }
        }

        private void OnMoveDocumentTabLeftActioned(object sender, ExecutedRoutedEventArgs eventArgs)
        {
            MoveDocumentTab(eventArgs.Parameter, -1);
        }

        private void OnMoveDocumentTabRightActioned(object sender, ExecutedRoutedEventArgs eventArgs)
        {
            MoveDocumentTab(eventArgs.Parameter, 1);
        }

        private void MoveDocumentTab(object? parameter, int offset)
        {
            if (parameter is not DocumentTab tab)
            {
                return;
            }

            int index = DOCUMENT_TABS.IndexOf(tab);
            int destination = index + offset;
            if (index < 0 || destination < 0 || destination >= DOCUMENT_TABS.Count)
            {
                return;
            }

            _syncingDocumentControls = true;
            DOCUMENT_TABS.Move(index, destination);
            _syncingDocumentControls = false;
            UpdateDocumentControls();
        }

        private Task SwitchDocumentTab_async(int offset)
        {
            if (_activeDocumentTab is not { } tab || DOCUMENT_TABS.Count < 2)
            {
                return Task.CompletedTask;
            }

            int index = DOCUMENT_TABS.IndexOf(tab);
            int destination = (index + offset + DOCUMENT_TABS.Count) % DOCUMENT_TABS.Count;
            return ActivateDocumentTab_async(DOCUMENT_TABS[destination]);
        }

        private void RememberClosedTab(DocumentTab tab, int index)
        {
            CLOSED_DOCUMENT_TABS.RemoveAll(entry => string.Equals(entry.Tab.Path, tab.Path, StringComparison.OrdinalIgnoreCase));
            CLOSED_DOCUMENT_TABS.Add((tab, index));
            if (CLOSED_DOCUMENT_TABS.Count > CLOSED_TAB_LIMIT)
            {
                CLOSED_DOCUMENT_TABS.RemoveAt(0);
            }
        }

        private Task ReopenClosedDocumentTab_async()
        {
            while (CLOSED_DOCUMENT_TABS.Count > 0)
            {
                var (tab, index) = CLOSED_DOCUMENT_TABS[^1];
                CLOSED_DOCUMENT_TABS.RemoveAt(CLOSED_DOCUMENT_TABS.Count - 1);
                if (FindDocumentTab(tab.Path) is not null)
                {
                    continue;
                }

                if (!File.Exists(tab.Path))
                {
                    _documentStatusTxt.Text = $"닫은 문서를 찾을 수 없습니다. {tab.Path}";
                    return Task.CompletedTask;
                }

                _syncingDocumentControls = true;
                DOCUMENT_TABS.Insert(Math.Min(index, DOCUMENT_TABS.Count), tab);
                _syncingDocumentControls = false;
                return ActivateDocumentTab_async(tab);
            }

            return Task.CompletedTask;
        }

        private void ClearActiveDocument()
        {
            RELOAD_TIMER.Stop();
            _loadCancellation?.Cancel();
            _watcher?.Dispose();
            _watcher = null;
            RememberDocumentReadingPosition(_activeDocumentTab);
            _activeDocumentTab = null;
            _recordRecentOnReady = false;
            _pendingFindTerm = null;
            _displayedPage = null;
            _readyPage = null;
            _findDocumentBtn.IsEnabled = false;
            _tocList.ItemsSource = null;
            UpdateDocumentControls();
            UpdateDocumentLibraryControls();
            PREVIEW.Clear();
            _documentStatusTxt.Text = EMPTY_DOCUMENT_STATUS;
            SaveDocumentLibrary();
        }

        private async Task<DocumentTab?> RestoreDocumentSession_async()
        {
            DocumentSession? session;
            try
            {
                session = await Task.Run(SESSION_STORE.Load);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                if (!_isClosed)
                {
                    _sessionLoaded = true;
                    _documentStatusTxt.Text = "이전 문서 세션을 읽을 수 없습니다.";
                }
                return null;
            }

            if (_isClosed)
            {
                return null;
            }

            _sessionLoaded = true;
            if (session?.Tabs is { } savedTabs)
            {
                foreach (SavedDocumentTab savedTab in savedTabs)
                {
                    string fullPath = Path.GetFullPath(savedTab.Path);
                    if (FindDocumentTab(fullPath) is null)
                    {
                        string readBoundary = GetWorkspaceFor(fullPath) ?? Path.GetDirectoryName(fullPath)!;
                        DOCUMENT_TABS.Add(new DocumentTab(fullPath, readBoundary)
                        {
                            Mode = Enum.IsDefined(savedTab.Mode) ? savedTab.Mode : READING_MODE.READING,
                            Position = savedTab.Position ?? new ReadingPosition()
                        });
                    }
                }
            }

            return FindDocumentTab(session?.ActivePath) ?? DOCUMENT_TABS.FirstOrDefault();
        }

        private void SaveDocumentSession()
        {
            if (!_sessionLoaded && DOCUMENT_TABS.Count == 0)
            {
                return;
            }

            try
            {
                var tabs = DOCUMENT_TABS.Select(tab => new SavedDocumentTab(tab.Path, tab.Mode, tab.Position)).ToArray();
                SESSION_STORE.Save(new DocumentSession(CurrentDocumentPath, tabs));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("DocShelf 문서 세션을 저장할 수 없습니다. {0}", exception.Message);
            }
        }
    }
}
