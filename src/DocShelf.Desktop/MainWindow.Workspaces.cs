using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const string PENDING_FOLDER = "폴더를 펼쳐 문서를 확인하세요.";
        private readonly WorkspaceStore WORKSPACE_STORE = new(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocShelf", "workspaces.json"));
        private IReadOnlyList<string> _workspacePaths = Array.Empty<string>();
        private bool _workspaceBusy;
        private bool _workspaceLoaded;

        private async void OnWindowLoadedActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_workspaceLoaded)
            {
                return;
            }

            _workspaceLoaded = true;
            SetWorkspaceBusy(true);
            try
            {
                _workspacePaths = await WORKSPACE_STORE.Load_async();
                RebuildWorkspaceTree();
                if (_documentPath is not null)
                {
                    await RefreshDocument_async();
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                _documentStatusTxt.Text = $"Workspace 목록을 읽을 수 없습니다. {exception.Message}";
            }
            finally
            {
                SetWorkspaceBusy(false);
            }
        }

        private async void OnAddWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            var picker = new OpenFolderDialog { Title = "Workspace 폴더 선택" };
            if (picker.ShowDialog(this) != true)
            {
                return;
            }

            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(picker.FolderName));
            if (_workspacePaths.Contains(root, StringComparer.OrdinalIgnoreCase))
            {
                if (FindWorkspaceRoot(root) is { } existingItem)
                {
                    existingItem.IsExpanded = true;
                    existingItem.IsSelected = true;
                }
                return;
            }

            await SaveWorkspacePaths_async(_workspacePaths.Append(root).ToArray(), root);
        }

        private async void OnRemoveWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_workspaceTree.SelectedItem is TreeViewItem { Tag: WorkspaceEntry { IsRoot: true } entry })
            {
                await SaveWorkspacePaths_async(_workspacePaths.Where(root => !string.Equals(root, entry.Path, StringComparison.OrdinalIgnoreCase)).ToArray());
            }
        }

        private async Task SaveWorkspacePaths_async(IReadOnlyList<string> paths, string? expandPath = null)
        {
            SetWorkspaceBusy(true);
            try
            {
                string? previousBoundary = _documentPath is { } currentPath ? GetWorkspaceFor(currentPath) : null;
                await WORKSPACE_STORE.Save_async(paths);
                _workspacePaths = paths;
                RebuildWorkspaceTree(expandPath);
                if (_documentPath is { } path && !string.Equals(previousBoundary, GetWorkspaceFor(path), StringComparison.OrdinalIgnoreCase))
                {
                    await RefreshDocument_async();
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _documentStatusTxt.Text = $"Workspace 목록을 저장할 수 없습니다. {exception.Message}";
            }
            finally
            {
                SetWorkspaceBusy(false);
            }
        }

        private void OnRefreshWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            string? selectedRoot = _workspaceTree.SelectedItem is TreeViewItem { Tag: WorkspaceEntry entry }
                ? GetWorkspaceFor(entry.Path) : null;
            RebuildWorkspaceTree(selectedRoot);
        }

        private async void OnWorkspaceSelectionChangedActioned(object sender, RoutedPropertyChangedEventArgs<object> eventArgs)
        {
            UpdateWorkspaceButtons();
            if (eventArgs.NewValue is TreeViewItem { Tag: WorkspaceEntry { IsDirectory: false } entry }
                && !string.Equals(entry.Path, _documentPath, StringComparison.OrdinalIgnoreCase) && GetWorkspaceFor(entry.Path) is { } root)
            {
                await OpenDocument_async(entry.Path, root);
            }
        }

        private string? GetWorkspaceFor(string path)
        {
            return _workspacePaths.Where(root => LocalDocumentPaths.IsWithin(root, path))
                .OrderByDescending(root => root.Length).FirstOrDefault();
        }

        private void SetWorkspaceBusy(bool busy)
        {
            _workspaceBusy = busy;
            UpdateWorkspaceButtons();
        }

        private void UpdateWorkspaceButtons()
        {
            _addWorkspaceBtn.IsEnabled = !_workspaceBusy;
            _refreshWorkspaceBtn.IsEnabled = !_workspaceBusy && _workspacePaths.Count > 0;
            _removeWorkspaceBtn.IsEnabled = !_workspaceBusy
                && _workspaceTree.SelectedItem is TreeViewItem { Tag: WorkspaceEntry { IsRoot: true } };
        }

        private void RebuildWorkspaceTree(string? expandPath = null)
        {
            _workspaceTree.Items.Clear();
            foreach (string path in _workspacePaths)
            {
                string name = Path.GetFileName(path);
                var entry = new WorkspaceEntry(path, name.Length == 0 ? path : name, IsDirectory: true, IsRoot: true);
                _workspaceTree.Items.Add(CreateWorkspaceItem(entry));
            }

            if (expandPath is not null && FindWorkspaceRoot(expandPath) is { } item)
            {
                item.IsSelected = true;
                item.IsExpanded = true;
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
            }

            return item;
        }

        private async void OnWorkspaceExpandedActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (sender is not TreeViewItem { Tag: WorkspaceEntry entry } item || eventArgs.OriginalSource != item
                || GetWorkspaceFor(entry.Path) is not { } workspace)
            {
                return;
            }

            item.Expanded -= OnWorkspaceExpandedActioned;
            item.Items.Clear();
            item.Items.Add("폴더 읽는 중…");
            try
            {
                IReadOnlyList<WorkspaceEntry> children = await Task.Run(() => WorkspaceStore.ListChildren(entry.Path, workspace));
                item.Items.Clear();
                foreach (WorkspaceEntry child in children)
                {
                    item.Items.Add(CreateWorkspaceItem(child));
                }

                if (children.Count == 0)
                {
                    item.Items.Add("표시할 폴더나 문서가 없습니다.");
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                item.Items.Clear();
                item.Items.Add("이 폴더를 읽을 수 없습니다.");
                item.Expanded += OnWorkspaceExpandedActioned;
            }
        }
    }
}
