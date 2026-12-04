using Avalonia;
using Avalonia.Automation;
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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private readonly Dictionary<string, WorkspaceSnapshot> WORKSPACE_SNAPSHOTS = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> PENDING_WORKSPACE_SCANS = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> WORKSPACE_ROOTS_TO_REFRESH = new(StringComparer.OrdinalIgnoreCase);
        private CancellationTokenSource? _workspaceScanCancellation;
        private bool _syncingWorkspaceTree;

        private void RebuildWorkspaceTree(string? expandPath = null, bool refreshSnapshots = true)
        {
            var roots = _workspaces.Select(workspace => new WorkspaceEntry(
                workspace.Path, workspace.DisplayName, IsDirectory: true, IsRoot: true)).ToArray();
            SynchronizeWorkspaceItems(_workspaceTree.Items, roots);

            if (expandPath is not null && FindWorkspaceRoot(expandPath) is { } item)
            {
                _workspaceTree.SelectedItem = item;
                item.IsExpanded = true;
            }

            if (refreshSnapshots)
            {
                RefreshWorkspaceSnapshots();
                ForgetUntrackedDocumentUpdates();
                SynchronizeDocumentUpdateWatchers();
            }
            RefreshHomeWorkspaces();
            UpdateHomeDocumentLists();
            UpdateWorkspaceButtons();
        }

        private void QueueWorkspaceTreeRefresh(string root)
        {
            WORKSPACE_ROOTS_TO_REFRESH.Add(root);
            RefreshChangedWorkspaceTrees();
        }

        private void RefreshChangedWorkspaceTrees()
        {
            if (_isClosed || _workspaceScanCancellation is not null || WORKSPACE_ROOTS_TO_REFRESH.Count == 0)
            {
                return;
            }

            string[] roots = WORKSPACE_ROOTS_TO_REFRESH.ToArray();
            WORKSPACE_ROOTS_TO_REFRESH.Clear();
            RefreshWorkspaceSnapshots(changedRoots: roots);
        }

        private void RefreshWorkspaceSnapshots(bool refreshExisting = false, IReadOnlyCollection<string>? changedRoots = null)
        {
            if (_isClosed)
            {
                return;
            }

            string[] registeredPaths = _workspaces.Select(workspace => workspace.Path).ToArray();
            var registered = registeredPaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string path in WORKSPACE_SNAPSHOTS.Keys.Where(path => !registered.Contains(path)).ToArray())
            {
                WORKSPACE_SNAPSHOTS.Remove(path);
            }
            PENDING_WORKSPACE_SCANS.RemoveWhere(path => !registered.Contains(path));
            PENDING_WORKSPACE_SCANS.UnionWith(registeredPaths.Where(path => refreshExisting || !WORKSPACE_SNAPSHOTS.ContainsKey(path)));
            if (changedRoots is not null)
            {
                PENDING_WORKSPACE_SCANS.UnionWith(changedRoots.Where(registered.Contains));
            }

            _workspaceScanCancellation?.Cancel();
            string[] paths = registeredPaths.Where(PENDING_WORKSPACE_SCANS.Contains).ToArray();
            if (paths.Length > 0)
            {
                _ = LoadWorkspaceSnapshots_async(paths, _workspaceExclusions, _readerSettings.ShowFoldersWithoutDocuments);
            }
        }

        private async Task LoadWorkspaceSnapshots_async(string[] paths, IReadOnlySet<string> exclusions, bool showFoldersWithoutDocuments)
        {
            using var request = new CancellationTokenSource();
            _workspaceScanCancellation = request;
            UpdateWorkspaceButtons();

            try
            {
                foreach (string path in paths)
                {
                    WorkspaceSnapshot snapshot = await Task.Run(async () =>
                    {
                        WorkspaceSnapshot scanned = WorkspaceStore.ScanDocuments(path, exclusions, showFoldersWithoutDocuments, request.Token);
                        IEnumerable<string> documents = scanned.Folders.Values.SelectMany(entries => entries)
                            .Where(entry => !entry.IsDirectory).Select(entry => entry.Path);
                        await InitializeDocumentBaselines_async(documents, path, request.Token);
                        return scanned;
                    }, request.Token);
                    request.Token.ThrowIfCancellationRequested();
                    WORKSPACE_SNAPSHOTS[path] = snapshot;
                    PENDING_WORKSPACE_SCANS.Remove(path);

                    if (FindWorkspaceRoot(path) is { } root)
                    {
                        if (snapshot.SkippedFolders)
                        {
                            var warning = new TextBlock();
                            warning.SetResourceReference(TextBlock.TextProperty, "UiWorkspaceFoldersSkipped");
                            ToolTip.SetTip(root, new StackPanel { Children = { new TextBlock { Text = path }, warning } });
                        }
                        else
                        {
                            ToolTip.SetTip(root, path);
                        }
                        ApplyWorkspaceFolderSnapshot(root, path, snapshot);
                    }
                    if (_workspaceTree.SelectedItem is null)
                    {
                        SyncWorkspaceDocumentSelection();
                    }
                    UpdateHomeWorkspaceCount(path, snapshot);
                }
                ForgetUntrackedDocumentUpdates();
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested)
            {
            }
            finally
            {
                if (_workspaceScanCancellation == request)
                {
                    _workspaceScanCancellation = null;
                    if (!_isClosed)
                    {
                        UpdateWorkspaceButtons();
                        RefreshChangedWorkspaceTrees();
                    }
                }
            }
        }

        private void SyncWorkspaceDocumentSelection()
        {
            if (_syncingWorkspaceTree)
            {
                return;
            }

            string? path = IsSettingsOrSupportOpen ? null : CurrentDocumentPath;
            TreeViewItem? selectedItem = _workspaceTree.SelectedItem as TreeViewItem;
            TreeViewItem? target = null;
            if (path is not null && GetWorkspaceFor(path) is { } root && FindWorkspaceRoot(root) is { } rootItem)
            {
                target = FindVisibleWorkspaceDocument(rootItem, path);
            }
            else if (path is null && selectedItem?.Tag is WorkspaceEntry { IsDirectory: true })
            {
                target = selectedItem;
            }

            if (ReferenceEquals(selectedItem, target))
            {
                return;
            }

            _syncingWorkspaceTree = true;
            try
            {
                _workspaceTree.SelectedItem = target;
            }
            finally
            {
                _syncingWorkspaceTree = false;
            }
        }

        private static TreeViewItem? FindVisibleWorkspaceDocument(TreeViewItem folder, string path)
        {
            if (!folder.IsExpanded)
            {
                return null;
            }

            foreach (TreeViewItem child in folder.Items.OfType<TreeViewItem>())
            {
                if (child.Tag is not WorkspaceEntry entry)
                {
                    continue;
                }
                if (entry.IsDirectory && LocalDocumentPaths.IsWithin(entry.Path, path))
                {
                    return FindVisibleWorkspaceDocument(child, path);
                }
                if (!entry.IsDirectory && string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase))
                {
                    return child;
                }
            }

            return null;
        }

        private TreeViewItem? FindWorkspaceRoot(string path)
        {
            return _workspaceTree.Items.OfType<TreeViewItem>().FirstOrDefault(item => item.Tag is WorkspaceEntry entry
                && string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        private TreeViewItem CreateWorkspaceItem(WorkspaceEntry entry, string root)
        {
            var item = new TreeViewItem { Header = entry.Name, Tag = entry, DataContext = root };
            item.Classes.Add(entry.IsDirectory ? "WorkspaceFolder" : "WorkspaceDocument");
            ToolTip.SetTip(item, entry.Path);
            if (entry.IsRoot)
            {
                var rename = new MenuItem { CommandParameter = entry.Path };
                rename.SetResourceReference(MenuItem.HeaderProperty, "UiRenameWorkspace");
                rename.Click += OnRenameWorkspaceActioned;
                var exclusions = new MenuItem();
                exclusions.SetResourceReference(MenuItem.HeaderProperty, "UiExcludedFoldersMenu");
                exclusions.Click += OnEditWorkspaceExclusionsActioned;
                var remove = new MenuItem { CommandParameter = entry.Path };
                remove.SetResourceReference(MenuItem.HeaderProperty, "UiRemoveWorkspace");
                remove.Click += OnRemoveWorkspaceActioned;
                // Filter bubbled requests before Avalonia attaches its menu handler.
                item.ContextRequested += OnWorkspaceRootContextRequestedActioned;
                item.ContextMenu = new ContextMenu { ItemsSource = new Control[] { rename, exclusions, new Separator(), remove } };
            }

            if (entry.IsDirectory)
            {
                item.Items.Add(CreateWorkspaceMessage(entry.IsRoot ? "UiScanningDocuments" : "UiExpandToSeeDocuments"));
                item.Expanded += OnWorkspaceExpandedActioned;
            }
            else
            {
                SetWorkspaceDocumentBadge(item, entry.Path);
                item.AddHandler(PointerPressedEvent, OnWorkspaceDocumentPointerPressedActioned, RoutingStrategies.Tunnel);
            }

            return item;
        }

        private static void OnWorkspaceRootContextRequestedActioned(object? sender, ContextRequestedEventArgs eventArgs)
        {
            if (eventArgs.Source is not Visual source || !ReferenceEquals(source.FindAncestorOfType<TreeViewItem>(includeSelf: true), sender))
            {
                eventArgs.Handled = true;
            }
        }

        private void UpdateWorkspaceDocumentBadge(string path)
        {
            foreach (TreeViewItem root in _workspaceTree.Items.OfType<TreeViewItem>())
            {
                if (root.Tag is WorkspaceEntry entry && LocalDocumentPaths.IsWithin(entry.Path, path)
                    && FindVisibleWorkspaceDocument(root, path) is { } item)
                {
                    SetWorkspaceDocumentBadge(item, path);
                }
            }
        }

        private void SetWorkspaceDocumentBadge(TreeViewItem item, string path)
        {
            bool unread = UNREAD_DOCUMENT_UPDATES.ContainsKey(path);
            item.Classes.Set("UnreadDocumentUpdate", unread);
            if (unread)
            {
                item.SetResourceReference(AutomationProperties.HelpTextProperty, "UiUnreadDocumentUpdate");
            }
            else
            {
                item.ClearValue(AutomationProperties.HelpTextProperty);
            }
        }

        private async void OnWorkspaceDocumentPointerPressedActioned(object? sender, PointerPressedEventArgs eventArgs)
        {
            if (sender is TreeViewItem { IsSelected: true, Tag: WorkspaceEntry entry } item
                && eventArgs.GetCurrentPoint(item).Properties.IsLeftButtonPressed && UNREAD_DOCUMENT_UPDATES.ContainsKey(entry.Path)
                && string.Equals(CurrentDocumentPath, entry.Path, StringComparison.OrdinalIgnoreCase))
            {
                eventArgs.Handled = true;
                await ConfirmActiveDocumentUpdate_async();
            }
        }

        private void OnWorkspaceExpandedActioned(object? sender, RoutedEventArgs eventArgs)
        {
            if (!_syncingWorkspaceTree && sender is TreeViewItem { DataContext: string root } item && eventArgs.Source == item
                && WORKSPACE_SNAPSHOTS.TryGetValue(root, out WorkspaceSnapshot? snapshot))
            {
                ApplyWorkspaceFolderSnapshot(item, root, snapshot);
            }
        }

        private void ApplyWorkspaceFolderSnapshot(TreeViewItem item, string root, WorkspaceSnapshot snapshot)
        {
            if (!item.IsExpanded || item.Tag is not WorkspaceEntry entry)
            {
                return;
            }

            IReadOnlyList<WorkspaceEntry> children = snapshot.Folders.GetValueOrDefault(entry.Path) ?? Array.Empty<WorkspaceEntry>();
            SynchronizeWorkspaceItems(item.Items, children, root);
            if (children.Count == 0)
            {
                item.Items.Add(CreateWorkspaceMessage(snapshot.SkippedFolders ? "UiWorkspaceFoldersSkipped" : "UiNoSupportedDocuments"));
                return;
            }

            foreach (TreeViewItem expanded in item.Items.OfType<TreeViewItem>().Where(child => child.IsExpanded))
            {
                ApplyWorkspaceFolderSnapshot(expanded, root, snapshot);
            }
        }

        private static TreeViewItem CreateWorkspaceMessage(string resourceKey)
        {
            var item = new TreeViewItem { Focusable = false, IsHitTestVisible = false };
            item.SetResourceReference(HeaderedSelectingItemsControl.HeaderProperty, resourceKey);
            return item;
        }

        private void SynchronizeWorkspaceItems(ItemCollection items, IReadOnlyList<WorkspaceEntry> entries, string? root = null)
        {
            var paths = entries.Select(entry => entry.Path).ToHashSet(StringComparer.Ordinal);
            var existing = new Dictionary<string, TreeViewItem>(StringComparer.Ordinal);
            bool wasSyncing = _syncingWorkspaceTree;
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
                    }
                    items.RemoveAt(index);
                }

                for (int index = 0; index < entries.Count; index++)
                {
                    WorkspaceEntry entry = entries[index];
                    if (existing.TryGetValue(entry.Path, out TreeViewItem? item) && item.Tag is WorkspaceEntry previous
                        && previous.IsDirectory == entry.IsDirectory)
                    {
                        if (!string.Equals(previous.Name, entry.Name, StringComparison.Ordinal))
                        {
                            item.Header = entry.Name;
                            item.Tag = entry;
                        }
                        if (!entry.IsDirectory)
                        {
                            SetWorkspaceDocumentBadge(item, entry.Path);
                        }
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
                            items.Remove(item);
                        }
                        item = CreateWorkspaceItem(entry, root ?? entry.Path);
                    }
                    items.Insert(index, item);
                }
            }
            finally
            {
                _syncingWorkspaceTree = wasSyncing;
            }
        }
    }
}
