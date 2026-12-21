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
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const int CLOSED_TAB_LIMIT = 20;

        private readonly ObservableCollection<DocumentTab> DOCUMENT_TABS = new();
        private readonly List<(DocumentTab Tab, int Index)> CLOSED_DOCUMENT_TABS = new();
        private readonly DocumentSessionStore SESSION_STORE = new();
        private DocumentTab? _activeDocumentTab;
        private DocumentTab? _previousDocumentTab;
        private bool _syncingDocumentControls;
        private bool _sessionLoaded;

        private string? CurrentDocumentPath => _activeDocumentTab?.Path;

        private Task OpenDocument_async(string path, string? readBoundary = null, string? anchor = null,
            ReadingPosition? savedPosition = null, READING_MODE mode = READING_MODE.READING, WorkspaceTextMatch? workspaceMatch = null, SectionReference? section = null)
        {
            if (_isClosed)
            {
                return Task.CompletedTask;
            }

            string fullPath = Path.GetFullPath(path);
            if (!LocalDocumentPaths.IsSupportedDocument(fullPath))
            {
                SetDocumentStatus(AppText.Get("UiSelectSupportedDocument"));
                return Task.CompletedTask;
            }
            if (IsDocumentMissing(fullPath))
            {
                return ShowMissingDocument_async(fullPath);
            }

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

            return ActivateDocumentTab_async(tab, workspaceMatch, section);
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

        private Task ActivateDocumentTab_async(DocumentTab tab, WorkspaceTextMatch? workspaceMatch = null, SectionReference? section = null)
        {
            if (IsDocumentMissing(tab.Path))
            {
                return ShowMissingDocument_async(tab.Path);
            }

            DismissSettingsOrSupport();
            RELOAD_TIMER.Stop();
            ResetDocumentReview(tab.Path);
            if (section is not null)
            {
                _requestedReviewPath = null;
            }
            bool switchingTabs = _activeDocumentTab is not null && _activeDocumentTab != tab;
            if (switchingTabs)
            {
                _previousDocumentTab = _activeDocumentTab;
                RememberDocumentReadingPosition(_activeDocumentTab);
                PREVIEW.Clear();
            }

            _activeDocumentTab = tab;
            if (workspaceMatch is not null)
            {
                tab.Mode = READING_MODE.SOURCE;
            }
            _recordRecentOnReady = true;
            _pendingFindTerm = null;
            _pendingWorkspaceMatch = workspaceMatch;
            _pendingSection = section;
            _displayedPage = null;
            _readyPage = null;
            _findDocumentBtn.IsEnabled = false;
            SetDocumentOutline(null);
            UpdateDocumentControls();
            UpdateDocumentLibraryControls();
            StartWatching(tab.Path);
            _ = CheckDocumentHistory_async(tab, recovered: true);
            return LoadDocument_async(restorePosition: false);
        }

        private void UpdateDocumentControls()
        {
            bool settingsOpen = _settingsView is not null;
            bool showReader = !IsSettingsOrSupportOpen && _activeDocumentTab is not null;
            _syncingDocumentControls = true;
            _documentTabList.SelectedItem = showReader ? _activeDocumentTab : null;
            _syncingDocumentControls = false;

            _readingModeBtn.IsChecked = _activeDocumentTab?.Mode == READING_MODE.READING;
            _sourceModeBtn.IsChecked = _activeDocumentTab?.Mode == READING_MODE.SOURCE;
            _reloadMenuItem.IsEnabled = showReader && !IsDocumentReviewOpen;
            _revealDocumentMenuItem.IsEnabled = showReader;
            _findDocumentBtn.IsEnabled = showReader && !IsDocumentReviewOpen && _readyPage is not null;
            _documentBar.IsVisible = DOCUMENT_TABS.Count > 0;
            _readerToolbar.IsVisible = showReader;
            _settingsHost.IsVisible = settingsOpen;
            _settingsNavBtn.Tag = settingsOpen ? "Active" : null;
            _supportPage.IsVisible = _showSupportPage;
            _supportNavBtn.Tag = _showSupportPage ? "Active" : null;
            bool showHome = !showReader && !IsSettingsOrSupportOpen;
            _welcomePanel.IsVisible = showHome;
            UpdateStatusBarVisibility();
            _homeBtn.Tag = showHome ? "Active" : null;
            UpdateDocumentReviewControls();
            ConfirmVisibleDocumentUpdate();
            SyncWorkspaceDocumentSelection();
            UpdateTocVisibility();
            UpdateDocumentStatus();
            UpdateExportControls();
            UpdateBreadcrumb();
            if (showReader && _activeDocumentTab is { } activeTab)
            {
                _documentTabList.ScrollIntoView(activeTab);
            }
        }

        private void UpdateBreadcrumb()
        {
            if (CurrentDocumentPath is not { } path)
            {
                _breadcrumbTxt.Text = string.Empty;
                ToolTip.SetTip(_breadcrumbTxt, null);
                return;
            }

            string basePath = GetWorkspaceFor(path) ?? Path.GetPathRoot(path)!;
            string rootLabel = GetWorkspaceName(basePath);
            _breadcrumbTxt.Text = rootLabel + "  ›  " + Path.GetRelativePath(basePath, path).Replace("\\", "  ›  ", StringComparison.Ordinal);
            ToolTip.SetTip(_breadcrumbTxt, path);
        }

        private async void OnDocumentTabSelectionChangedActioned(object sender, SelectionChangedEventArgs eventArgs)
        {
            if (_syncingDocumentControls || _documentTabList.SelectedItem is not DocumentTab tab)
            {
                return;
            }

            if (tab == _activeDocumentTab)
            {
                await ConfirmActiveDocumentUpdate_async();
            }
            else
            {
                await ActivateDocumentTab_async(tab);
            }
        }

        private async void OnReadingModeChangedActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_activeDocumentTab is { } tab && sender is RadioButton { Tag: string modeName }
                && Enum.TryParse(modeName, out READING_MODE mode))
            {
                await ChangeReadingMode_async(tab, mode);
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

        private async void OnCloseDocumentTabActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (((sender as Button)?.CommandParameter ?? (sender as MenuItem)?.CommandParameter) is DocumentTab tab)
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
            else if (DOCUMENT_TABS.Count > 0 && !IsSettingsOrSupportOpen)
            {
                await ActivateDocumentTab_async(DOCUMENT_TABS[Math.Min(index, DOCUMENT_TABS.Count - 1)]);
            }
            else
            {
                ClearActiveDocument();
            }
        }

        private async void OnCloseOtherDocumentTabsActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (((sender as Button)?.CommandParameter ?? (sender as MenuItem)?.CommandParameter) is not DocumentTab tab || !DOCUMENT_TABS.Contains(tab))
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

        private void OnMoveDocumentTabLeftActioned(object sender, RoutedEventArgs eventArgs)
        {
            MoveDocumentTab((sender as Button)?.CommandParameter ?? (sender as MenuItem)?.CommandParameter, -1);
        }

        private void OnMoveDocumentTabRightActioned(object sender, RoutedEventArgs eventArgs)
        {
            MoveDocumentTab((sender as Button)?.CommandParameter ?? (sender as MenuItem)?.CommandParameter, 1);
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
            int count = DOCUMENT_TABS.Count;
            if (count == 0 || (count == 1 && _activeDocumentTab is not null))
            {
                if (count == 1)
                {
                    CloseSettingsOrSupport();
                }
                return Task.CompletedTask;
            }

            int destination = _activeDocumentTab is { } tab ? (DOCUMENT_TABS.IndexOf(tab) + offset + count) % count
                : offset > 0 ? 0 : count - 1;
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

                if (IsDocumentMissing(tab.Path))
                {
                    return ShowMissingDocument_async(tab.Path);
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
            _pendingWorkspaceMatch = null;
            _pendingSection = null;
            _displayedPage = null;
            _readyPage = null;
            ResetDocumentReview(null);
            _findDocumentBtn.IsEnabled = false;
            SetDocumentOutline(null);
            UpdateDocumentControls();
            UpdateDocumentLibraryControls();
            PREVIEW.Clear();
            _documentStatusTxt.SetResourceReference(TextBlock.TextProperty, "UiEmptyDocumentStatus");
            _documentStatusTxt.Tag = "Empty";
            UpdateStatusBarVisibility();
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
                    SetDocumentStatus(AppText.Get("UiReadSessionError"));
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

            UpdateDocumentControls();
            return FindDocumentTab(session?.ActivePath);
        }

        private void SaveDocumentSession()
        {
            var tabs = DOCUMENT_TABS.Where(tab => !IsQuickStartDocument(tab.Path))
                .Select(tab => new SavedDocumentTab(tab.Path, tab.Mode, tab.Position)).ToArray();
            if (!_sessionLoaded && tabs.Length == 0)
            {
                return;
            }

            try
            {
                string? activePath = IsQuickStartDocument(CurrentDocumentPath) ? null : CurrentDocumentPath;
                SESSION_STORE.Save(new DocumentSession(activePath, tabs));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning(AppText.Get("UiSaveSessionLog"), exception.Message);
            }
        }
    }
}
