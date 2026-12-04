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
using System.IO;
using System.Linq;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const double COMPACT_HOME_WIDTH = 550;
        private static readonly string QUICK_START_PATH = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "Guide", "Quick-Start.md"));
        private bool _homeRequested;

        private static bool IsQuickStartDocument(string? path) => string.Equals(path, QUICK_START_PATH,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

        private sealed record HomeDocumentRow(DocumentLibraryEntry Entry, string? Details, string? ActiveTag = null, bool HasUnreadUpdate = false)
        {
            public string? UpdateHelpText => HasUnreadUpdate ? AppText.Get("UiUnreadDocumentUpdate") : null;
        }

        private sealed class HomeWorkspaceRow : INotifyPropertyChanged
        {
            private string _details;

            public HomeWorkspaceRow(RegisteredWorkspace workspace)
            {
                Path = workspace.Path;
                Name = workspace.DisplayName;
                _details = workspace.Path;
            }

            public string Path { get; }
            public string Name { get; }
            public string Details => _details;
            public event PropertyChangedEventHandler? PropertyChanged;

            public void SetDocumentCount(int count, bool skipped)
            {
                _details = skipped && count == 0 ? AppText.Format("UiWorkspaceCountUnavailable", Path)
                    : skipped ? AppText.Format("UiWorkspaceKnownCount", count, Path) : AppText.Format("UiWorkspaceDocumentCount", count, Path);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Details)));
            }
        }

        private void OnShowHomeActioned(object sender, RoutedEventArgs eventArgs)
        {
            _homeRequested = true;
            bool pageClosed = DismissSettingsOrSupport();
            if (_activeDocumentTab is not null)
            {
                ClearActiveDocument();
            }
            else if (pageClosed)
            {
                UpdateDocumentControls();
                UpdateDocumentLibraryControls();
            }
        }

        private async void OnOpenQuickStartActioned(object? sender, RoutedEventArgs eventArgs)
        {
            await OpenDocument_async(QUICK_START_PATH, Path.GetDirectoryName(QUICK_START_PATH));
        }

        private void OnHomeContentSizeChangedActioned(object sender, SizeChangedEventArgs eventArgs)
        {
            if (!eventArgs.WidthChanged)
            {
                return;
            }

            bool compact = eventArgs.NewSize.Width < COMPACT_HOME_WIDTH;
            _homeActionsGrid.Columns = compact ? 1 : 3;
            _homeLists.ColumnDefinitions[1].Width = new GridLength(compact ? 0 : 25);
            _homeLists.ColumnDefinitions[2].Width = new GridLength(compact ? 0 : 1, compact ? GridUnitType.Pixel : GridUnitType.Star);
            _homeListsDivider.IsVisible = !(compact);
            _homeRecentPanel.Margin = compact ? new Thickness(0, 22, 0, 0) : new Thickness();
            Grid.SetColumn(_homeRecentPanel, compact ? 0 : 2);
            Grid.SetRow(_homeRecentPanel, compact ? 1 : 0);
        }

        private void OnHomeDragOverActioned(object? sender, DragEventArgs eventArgs)
        {
            OnDocumentDragOverActioned(sender, eventArgs);
            ((Button)sender!).Tag = eventArgs.DragEffects == DragDropEffects.Copy ? "DropReady" : null;
        }

        private void OnHomeDragLeaveActioned(object? sender, DragEventArgs eventArgs)
        {
            ((Button)sender!).Tag = null;
        }

        private void OnHomeDropActioned(object? sender, DragEventArgs eventArgs)
        {
            ((Button)sender!).Tag = null;
            OnDocumentDropActioned(sender, eventArgs);
        }

        private void OnHomeWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (sender is not Button { DataContext: HomeWorkspaceRow row } || FindWorkspaceRoot(row.Path) is not { } item)
            {
                return;
            }

            if (!_workspaceSidebar.IsVisible)
            {
                ToggleWorkspaceSidebar();
            }

            _workspaceTree.SelectedItem = item;
            item.IsExpanded = true;
            item.BringIntoView();
        }

        private string GetWorkspaceName(string path)
        {
            return FindRegisteredWorkspace(path)?.DisplayName ?? RegisteredWorkspace.GetFolderName(path);
        }

        private void RefreshHomeWorkspaces()
        {
            HomeWorkspaceRow[] rows = _workspaces.Select(workspace => new HomeWorkspaceRow(workspace)).ToArray();
            foreach (HomeWorkspaceRow row in rows)
            {
                if (WORKSPACE_SNAPSHOTS.TryGetValue(row.Path, out WorkspaceSnapshot? snapshot))
                {
                    row.SetDocumentCount(snapshot.DocumentCount, snapshot.SkippedFolders);
                }
            }

            _homeWorkspacesList.ItemsSource = rows;
            _homeWorkspacesTitleTxt.Text = AppText.Format("UiWorkspacesTotal", rows.Length);
            bool empty = rows.Length == 0;
            _homeWorkspacesEmptyTxt.IsVisible = empty;
            _workspaceSidebarEmptyTxt.IsVisible = empty;
        }

        private void UpdateHomeWorkspaceCount(string path, WorkspaceSnapshot snapshot)
        {
            HomeWorkspaceRow? row = (_homeWorkspacesList.ItemsSource as HomeWorkspaceRow[])?.FirstOrDefault(
                entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));
            row?.SetDocumentCount(snapshot.DocumentCount, snapshot.SkippedFolders);
        }

        private void UpdateHomeDocumentLists()
        {
            DateTimeOffset now = DateTimeOffset.Now;
            _recentDocumentsList.ItemsSource = RECENT_DOCUMENTS.Select(entry =>
            {
                string? root = GetWorkspaceFor(entry.Path);
                string source = root is null ? AppText.Get("UiStandaloneDocuments") : GetWorkspaceName(root);
                return new HomeDocumentRow(entry, $"{source} · {GetRecentTimeLabel(entry.LastOpenedAt, now)}");
            }).ToArray();

            HomeDocumentRow[] standalone = STANDALONE_DOCUMENTS.Where(entry => GetWorkspaceFor(entry.Path) is null)
                .Select(entry => new HomeDocumentRow(entry, null, !IsSettingsOrSupportOpen && string.Equals(entry.Path, CurrentDocumentPath, StringComparison.OrdinalIgnoreCase)
                    ? "Active" : null, UNREAD_DOCUMENT_UPDATES.ContainsKey(entry.Path))).ToArray();
            _standaloneDocumentsList.ItemsSource = standalone;
            _standaloneEmptyTxt.IsVisible = standalone.Length == 0;
            _standaloneEmptyTxt.Text = !_documentLibraryInitialized ? AppText.Get("UiLoading")
                : _standaloneDocumentsLoaded ? AppText.Get("UiNoStandaloneDocuments") : AppText.Get("UiStandaloneLoadError");
        }

        private static string GetRecentTimeLabel(DateTimeOffset openedAt, DateTimeOffset now)
        {
            TimeSpan elapsed = now - openedAt;
            if (elapsed.TotalMinutes < 1)
            {
                return AppText.Get("UiJustNow");
            }
            if (elapsed.TotalHours < 1)
            {
                return AppText.Format("UiMinutesAgo", (int)elapsed.TotalMinutes);
            }
            if (elapsed.TotalDays < 1)
            {
                return AppText.Format("UiHoursAgo", (int)elapsed.TotalHours);
            }
            return openedAt.ToLocalTime().ToString("yyyy.MM.dd");
        }
    }
}
