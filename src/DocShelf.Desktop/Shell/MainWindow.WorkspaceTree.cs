using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const string PENDING_FOLDER = "폴더를 펼쳐 문서를 확인하세요.";
        private readonly Dictionary<TreeViewItem, WorkspaceFolderState> WORKSPACE_FOLDERS = new();
        private readonly DispatcherTimer WORKSPACE_REFRESH_TIMER = new() { Interval = TimeSpan.FromMilliseconds(250) };
        private bool _syncingWorkspaceTree;

        private sealed class WorkspaceFolderState
        {
            public FileSystemWatcher? Watcher { get; set; }
            public bool IsLoading { get; set; }
            public bool RefreshPending { get; set; }
        }

        private void RebuildWorkspaceTree(string? expandPath = null)
        {
            var roots = _workspacePaths.Select(path =>
            {
                string name = Path.GetFileName(path);
                return new WorkspaceEntry(path, name.Length == 0 ? path : name, IsDirectory: true, IsRoot: true);
            }).ToArray();
            SynchronizeWorkspaceItems(_workspaceTree.Items, roots);

            if (expandPath is not null && FindWorkspaceRoot(expandPath) is { } item)
            {
                item.IsSelected = true;
                item.IsExpanded = true;
                EnsureWorkspaceFolderWatched(item);
            }

            UpdateWorkspaceButtons();
        }

        private TreeViewItem? FindWorkspaceRoot(string path)
        {
            return _workspaceTree.Items.OfType<TreeViewItem>().FirstOrDefault(item => item.Tag is WorkspaceEntry entry
                && string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        private TreeViewItem CreateWorkspaceItem(WorkspaceEntry entry)
        {
            var item = new TreeViewItem { Header = entry.Name, Tag = entry, ToolTip = entry.Path };
            if (entry.IsDirectory)
            {
                item.Items.Add(PENDING_FOLDER);
                item.Expanded += OnWorkspaceExpandedActioned;
                item.Collapsed += OnWorkspaceCollapsedActioned;
            }

            return item;
        }

        private void OnWorkspaceExpandedActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (sender is TreeViewItem item && eventArgs.OriginalSource == item)
            {
                EnsureWorkspaceFolderWatched(item);
            }
        }

        private void OnWorkspaceCollapsedActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (sender is TreeViewItem item && eventArgs.OriginalSource == item)
            {
                StopWorkspaceBranch(item);
            }
        }

        private void EnsureWorkspaceFolderWatched(TreeViewItem item)
        {
            if (_isClosed || !item.IsExpanded || item.Tag is not WorkspaceEntry { IsDirectory: true }
                || WORKSPACE_FOLDERS.ContainsKey(item))
            {
                return;
            }

            var state = new WorkspaceFolderState();
            WORKSPACE_FOLDERS.Add(item, state);
            if (item.Items.Count == 1 && item.Items[0] is string)
            {
                item.Items[0] = "폴더 읽는 중…";
            }
            _ = RefreshWorkspaceFolder_async(item, state);
        }

        private void StartWorkspaceWatcher(TreeViewItem item, WorkspaceFolderState state, string path)
        {
            FileSystemWatcher? watcher = null;
            try
            {
                watcher = new FileSystemWatcher(path) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                watcher.Created += (sender, _) => OnWorkspaceWatchedActioned(item, state, sender);
                watcher.Deleted += (sender, _) => OnWorkspaceWatchedActioned(item, state, sender);
                watcher.Renamed += (sender, _) => OnWorkspaceWatchedActioned(item, state, sender);
                watcher.Error += (sender, _) => OnWorkspaceWatchedActioned(item, state, sender, restart: true);
                state.Watcher = watcher;
                watcher.EnableRaisingEvents = true;
                item.ToolTip = path;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                watcher?.Dispose();
                state.Watcher = null;
                item.ToolTip = $"{path}\n자동 갱신을 사용할 수 없습니다. 새로고침으로 목록을 갱신할 수 있습니다.";
            }
        }

        private void OnWorkspaceWatchedActioned(TreeViewItem item, WorkspaceFolderState state, object sender, bool restart = false)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (_isClosed || !WORKSPACE_FOLDERS.TryGetValue(item, out WorkspaceFolderState? current)
                    || current != state || !ReferenceEquals(state.Watcher, sender))
                {
                    return;
                }

                if (restart)
                {
                    state.Watcher?.Dispose();
                    state.Watcher = null;
                }

                state.RefreshPending = true;
                WORKSPACE_REFRESH_TIMER.Start();
            }));
        }

        private void OnWorkspaceRefreshTimerActioned(object? sender, EventArgs eventArgs)
        {
            WORKSPACE_REFRESH_TIMER.Stop();
            foreach (var (item, state) in WORKSPACE_FOLDERS.ToArray())
            {
                if (state.RefreshPending && !state.IsLoading)
                {
                    _ = RefreshWorkspaceFolder_async(item, state);
                }
            }
        }

        private void RefreshVisibleWorkspaceFolders()
        {
            foreach (WorkspaceFolderState state in WORKSPACE_FOLDERS.Values)
            {
                state.RefreshPending = true;
            }
            WORKSPACE_REFRESH_TIMER.Start();
        }

        private async Task RefreshWorkspaceFolder_async(TreeViewItem item, WorkspaceFolderState state)
        {
            if (_isClosed || item.Tag is not WorkspaceEntry { IsDirectory: true } entry || GetWorkspaceFor(entry.Path) is not { } root
                || !WORKSPACE_FOLDERS.TryGetValue(item, out WorkspaceFolderState? current) || current != state)
            {
                return;
            }

            state.IsLoading = true;
            state.RefreshPending = false;
            IReadOnlySet<string> exclusions = _workspaceExclusions;
            try
            {
                if (state.Watcher is null)
                {
                    LocalDocumentPaths.EnsureWithinRoot(entry.Path, root);
                    StartWorkspaceWatcher(item, state, entry.Path);
                }

                IReadOnlyList<WorkspaceEntry> children = await Task.Run(() => WorkspaceStore.ListChildren(entry.Path, root, exclusions));
                if (_isClosed || !WORKSPACE_FOLDERS.TryGetValue(item, out current) || current != state)
                {
                    return;
                }

                if (!ReferenceEquals(exclusions, _workspaceExclusions))
                {
                    state.RefreshPending = true;
                    return;
                }

                SynchronizeWorkspaceItems(item.Items, children);
                if (children.Count == 0)
                {
                    item.Items.Add("표시할 폴더나 문서가 없습니다.");
                }

                foreach (TreeViewItem child in item.Items.OfType<TreeViewItem>())
                {
                    EnsureWorkspaceFolderWatched(child);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (!_isClosed && WORKSPACE_FOLDERS.TryGetValue(item, out current) && current == state)
                {
                    SynchronizeWorkspaceItems(item.Items, Array.Empty<WorkspaceEntry>());
                    item.Items.Add("이 폴더를 읽을 수 없습니다.");
                }
            }
            finally
            {
                state.IsLoading = false;
                if (!_isClosed && state.RefreshPending && WORKSPACE_FOLDERS.TryGetValue(item, out current) && current == state)
                {
                    WORKSPACE_REFRESH_TIMER.Start();
                }
            }
        }

        private void SynchronizeWorkspaceItems(ItemCollection items, IReadOnlyList<WorkspaceEntry> entries)
        {
            var paths = entries.Select(entry => entry.Path).ToHashSet(StringComparer.Ordinal);
            var existing = new Dictionary<string, TreeViewItem>(StringComparer.Ordinal);
            _syncingWorkspaceTree = true;
            try
            {
                for (int index = items.Count - 1; index >= 0; index--)
                {
                    if (items[index] is TreeViewItem { Tag: WorkspaceEntry entry } child)
                    {
                        if (paths.Contains(entry.Path))
                        {
                            existing[entry.Path] = child;
                            continue;
                        }
                        StopWorkspaceBranch(child);
                    }
                    items.RemoveAt(index);
                }

                for (int index = 0; index < entries.Count; index++)
                {
                    WorkspaceEntry entry = entries[index];
                    if (existing.TryGetValue(entry.Path, out TreeViewItem? item) && item.Tag is WorkspaceEntry previous
                        && previous.IsDirectory == entry.IsDirectory)
                    {
                        int oldIndex = items.IndexOf(item);
                        if (oldIndex == index)
                        {
                            continue;
                        }
                        items.RemoveAt(oldIndex);
                    }
                    else
                    {
                        if (item is not null)
                        {
                            StopWorkspaceBranch(item);
                            items.Remove(item);
                        }
                        item = CreateWorkspaceItem(entry);
                    }
                    items.Insert(index, item);
                }
            }
            finally
            {
                _syncingWorkspaceTree = false;
            }
        }

        private void StopWorkspaceBranch(TreeViewItem item)
        {
            if (WORKSPACE_FOLDERS.Remove(item, out WorkspaceFolderState? state))
            {
                state.Watcher?.Dispose();
            }

            foreach (TreeViewItem child in item.Items.OfType<TreeViewItem>())
            {
                StopWorkspaceBranch(child);
            }
        }

        private void StopWorkspaceWatchers()
        {
            WORKSPACE_REFRESH_TIMER.Stop();
            foreach (WorkspaceFolderState state in WORKSPACE_FOLDERS.Values)
            {
                state.Watcher?.Dispose();
            }
            WORKSPACE_FOLDERS.Clear();
        }
    }
}
