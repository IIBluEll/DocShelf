using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const int WORKSPACE_SEARCH_LIMIT = 100;

        private CancellationTokenSource? _workspaceSearchCancellation;
        private readonly WorkspaceStore WORKSPACE_STORE = new(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocShelf", "workspaces.json"));

        private IReadOnlyList<string> _workspacePaths = Array.Empty<string>();
        private IReadOnlySet<string> _workspaceExclusions = WorkspaceStore.DefaultExcludedDirectories.ToHashSet(StringComparer.OrdinalIgnoreCase);

        private bool _workspaceBusy;
        private bool _workspaceLoaded;

        private async void OnWorkspaceSearchActioned(object sender , RoutedEventArgs eventArgs)
        {
            await SearchWorkspaceFiles_async();
        }

        private async void OnWorkspaceSearchKeyDownActioned(object sender , KeyEventArgs eventArgs)
        {
            if ( eventArgs.Key == Key.Enter )
            {
                eventArgs.Handled = true;
                await SearchWorkspaceFiles_async();
            }
        }

        private sealed record WorkspaceSearchResult(string Path, string Name, string? FindTerm, int MatchIndex, int MatchLength)
        {
            public string Prefix => MatchLength == 0 ? Name : Name.Substring(0, MatchIndex);
            public string Match => MatchLength == 0 ? string.Empty : Name.Substring(MatchIndex, MatchLength);
            public string Suffix => MatchLength == 0 ? string.Empty : Name.Substring(MatchIndex + MatchLength);
        }

        private async void OnWorkspaceSearchResultActioned(object sender , RoutedEventArgs eventArgs)
        {
            if ( sender is Button { DataContext: WorkspaceSearchResult result } && GetWorkspaceFor(result.Path) is { } root )
            {
                await OpenDocument_async(result.Path , root , findTerm: result.FindTerm);
            }
        }

        private async Task SearchWorkspaceFiles_async()
        {
            ShowWorkspaceSearchPanel();
            _workspaceSearchCancellation?.Cancel();
            _workspaceSearchResults.ItemsSource = null;

            string query = _workspaceSearchInput.Text.Trim();
            bool searchContents = _searchDocumentContents.IsChecked == true;
            if ( query.Length == 0 || _workspacePaths.Count == 0 )
            {
                _workspaceSearchStatusTxt.Text = _workspacePaths.Count == 0
                    ? "먼저 Workspace를 등록하세요."
                    : "Workspace 검색어를 입력하세요.";
                return;
            }

            string[] roots = _workspacePaths.ToArray();
            IReadOnlySet<string> exclusions = _workspaceExclusions;
            using var search = new CancellationTokenSource();
            _workspaceSearchCancellation = search;
            _workspaceSearchStatusTxt.Text = "검색 중…";

            try
            {
                var result = await Task.Run(() => FindWorkspaceFiles(roots, query, searchContents, exclusions, search.Token), search.Token);
                if ( _isClosed || search.IsCancellationRequested )
                {
                    return;
                }

                _workspaceSearchResults.ItemsSource = result.Matches
                    .Take(WORKSPACE_SEARCH_LIMIT)
                    .Select(entry => searchContents
                        ? new WorkspaceSearchResult(entry.Path, entry.Name, query, 0, 0)
                        : new WorkspaceSearchResult(entry.Path, entry.Name, null,
                            entry.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase), query.Length))
                    .ToArray();

                string status = result.Matches.Count switch
                {
                    0 => "일치하는 파일이 없습니다.",
                    > WORKSPACE_SEARCH_LIMIT => $"최대 {WORKSPACE_SEARCH_LIMIT}개까지 표시합니다.",
                    _ => $"{result.Matches.Count}개 파일"
                };

                _workspaceSearchStatusTxt.Text = result.SkippedItem
                    ? $"{status} 일부 폴더 또는 파일을 읽을 수 없었습니다."
                    : status;
            }
            catch ( OperationCanceledException ) when ( search.IsCancellationRequested )
            {
            }
            finally
            {
                if ( _workspaceSearchCancellation == search )
                {
                    _workspaceSearchCancellation = null;
                }
            }
        }

        private static (List<WorkspaceEntry> Matches, bool SkippedItem) FindWorkspaceFiles(
            IReadOnlyList<string> roots, string query, bool searchContents, IReadOnlySet<string> exclusions, CancellationToken cancellationToken)
        {
            var matches = new List<WorkspaceEntry>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<(string Folder, string Root)>();
            bool skippedItem = false;

            foreach ( string root in roots.Reverse() )
            {
                pending.Push((root, root));
            }

            while ( pending.TryPop(out var directory) )
            {
                cancellationToken.ThrowIfCancellationRequested();
                if ( !visited.Add(directory.Folder) )
                {
                    continue;
                }

                IReadOnlyList<WorkspaceEntry> children;
                try
                {
                    children = WorkspaceStore.ListChildren(directory.Folder, directory.Root, exclusions);
                }
                catch ( Exception exception ) when ( exception is IOException or UnauthorizedAccessException )
                {
                    skippedItem = true;
                    continue;
                }

                foreach ( WorkspaceEntry child in children )
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if ( child.IsDirectory )
                    {
                        pending.Push((child.Path, directory.Root));
                        continue;
                    }

                    bool isMatch;
                    try
                    {
                        isMatch = searchContents
                            ? ContainsWorkspaceText(child.Path , directory.Root , query , cancellationToken)
                            : child.Name.Contains(query , StringComparison.OrdinalIgnoreCase);
                    }
                    catch ( Exception exception ) when ( exception is IOException or UnauthorizedAccessException )
                    {
                        skippedItem = true;
                        continue;
                    }

                    if ( isMatch )
                    {
                        matches.Add(child);
                        if ( matches.Count > WORKSPACE_SEARCH_LIMIT )
                        {
                            return (matches, skippedItem);
                        }
                    }
                }
            }

            return (matches, skippedItem);
        }

        private static bool ContainsWorkspaceText(string path , string root , string query , CancellationToken cancellationToken)
        {
            using var reader = new StreamReader(LocalDocumentPaths.OpenRead(path, root));

            while ( reader.ReadLine() is { } line )
            {
                cancellationToken.ThrowIfCancellationRequested();
                if ( line.Contains(query , StringComparison.OrdinalIgnoreCase) )
                {
                    return true;
                }
            }

            return false;
        }

        private async void OnWindowLoadedActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_workspaceLoaded)
            {
                return;
            }

            _workspaceLoaded = true;
            SetWorkspaceBusy(true);
            await LoadWorkspaceExclusions_async();
            try
            {
                if (_isClosed)
                {
                    return;
                }

                _workspacePaths = await WORKSPACE_STORE.Load_async();
                if (_isClosed)
                {
                    return;
                }
                RebuildWorkspaceTree();
                if (CurrentDocumentPath is not null)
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

            if (_isClosed)
            {
                return;
            }

            await LoadDocumentLibrary_async();
            if (_isClosed)
            {
                return;
            }

            DocumentTab? restoredTab = _readerSettings.RestoreSession ? await RestoreDocumentSession_async() : null;
            if (!_isClosed && _activeDocumentTab is null)
            {
                await OpenStartupDocument_async();
                if (!_isClosed && _activeDocumentTab is null && restoredTab is not null)
                {
                    await ActivateDocumentTab_async(restoredTab);
                }
            }
        }

        private async Task OpenStartupDocument_async()
        {
            string[] arguments = Environment.GetCommandLineArgs();

            // 첫 항목은 실행 파일 이름입니다.
            if ( arguments.Length == 1 )
            {
                return;
            }

            if ( arguments.Length != 2 )
            {
                _documentStatusTxt.Text = "Markdown 파일 경로를 한 개만 지정해 주세요.";
                return;
            }

            string path = arguments[1];
            if ( !LocalDocumentPaths.IsMarkdown(path) )
            {
                _documentStatusTxt.Text = "Markdown 파일(.md 또는 .markdown)을 지정해 주세요.";
                return;
            }

            if ( !File.Exists(path) )
            {
                _documentStatusTxt.Text = $"파일을 찾을 수 없거나 접근할 수 없습니다. {path}";
                return;
            }

            await OpenDocument_async(path);
        }

        private async void OnAddWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_isClosed || _workspaceBusy)
            {
                return;
            }

            var picker = new OpenFolderDialog { Title = "Workspace 폴더 선택" };
            if (picker.ShowDialog(this) == true)
            {
                await AddWorkspaceFolder_async(picker.FolderName);
            }
        }

        private Task AddWorkspaceFolder_async(string path)
        {
            if (_isClosed || _workspaceBusy)
            {
                return Task.CompletedTask;
            }

            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (_workspacePaths.Contains(root, StringComparer.OrdinalIgnoreCase))
            {
                if (FindWorkspaceRoot(root) is { } existingItem)
                {
                    existingItem.IsExpanded = true;
                    existingItem.IsSelected = true;
                }
                return Task.CompletedTask;
            }

            return SaveWorkspacePaths_async(_workspacePaths.Append(root).ToArray(), root);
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
            if (_isClosed || _workspaceBusy)
            {
                return;
            }

            SetWorkspaceBusy(true);
            try
            {
                await WORKSPACE_STORE.Save_async(paths);
                if (_isClosed)
                {
                    return;
                }
                string? previousBoundary = CurrentDocumentPath is { } currentPath ? GetWorkspaceFor(currentPath) : null;
                _workspacePaths = paths;
                ResetWorkspaceSearchResults();
                RebuildWorkspaceTree(expandPath);
                if (CurrentDocumentPath is { } path && !string.Equals(previousBoundary, GetWorkspaceFor(path), StringComparison.OrdinalIgnoreCase))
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
                if (!_isClosed)
                {
                    SetWorkspaceBusy(false);
                }
            }
        }

        private void OnRefreshWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            string? selectedRoot = _workspaceTree.SelectedItem is TreeViewItem { Tag: WorkspaceEntry entry }
                ? GetWorkspaceFor(entry.Path) : null;
            RebuildWorkspaceTree(selectedRoot);
            RefreshVisibleWorkspaceFolders();
        }

        private async void OnWorkspaceSelectionChangedActioned(object sender, RoutedPropertyChangedEventArgs<object> eventArgs)
        {
            UpdateWorkspaceButtons();
            if (!_syncingWorkspaceTree && eventArgs.NewValue is TreeViewItem { Tag: WorkspaceEntry { IsDirectory: false } entry }
                && !string.Equals(entry.Path, CurrentDocumentPath, StringComparison.OrdinalIgnoreCase) && GetWorkspaceFor(entry.Path) is { } root)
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
            _workspaceExclusionsBtn.IsEnabled = !_workspaceBusy;
            _refreshWorkspaceBtn.IsEnabled = !_workspaceBusy && _workspacePaths.Count > 0;
            _removeWorkspaceBtn.IsEnabled = !_workspaceBusy
                && _workspaceTree.SelectedItem is TreeViewItem { Tag: WorkspaceEntry { IsRoot: true } };
        }

        private async Task LoadWorkspaceExclusions_async()
        {
            try
            {
                _workspaceExclusions = await WORKSPACE_STORE.LoadExclusions_async();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                _documentStatusTxt.Text = "제외 폴더 설정을 읽을 수 없어 기본값을 적용했습니다.";
            }
        }

        private async void OnEditWorkspaceExclusionsActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_isClosed || _workspaceBusy)
            {
                return;
            }

            var dialog = new WorkspaceExclusionsWindow(_workspaceExclusions.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray())
            {
                Owner = this
            };
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            SetWorkspaceBusy(true);
            try
            {
                await WORKSPACE_STORE.SaveExclusions_async(dialog.ExcludedDirectories);
                if (_isClosed)
                {
                    return;
                }

                _workspaceExclusions = dialog.ExcludedDirectories.ToHashSet(StringComparer.OrdinalIgnoreCase);
                ResetWorkspaceSearchResults();
                RefreshVisibleWorkspaceFolders();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _documentStatusTxt.Text = $"제외 폴더 설정을 저장할 수 없습니다. {exception.Message}";
            }
            finally
            {
                if (!_isClosed)
                {
                    SetWorkspaceBusy(false);
                }
            }
        }

        private void ResetWorkspaceSearchResults()
        {
            _workspaceSearchCancellation?.Cancel();
            _workspaceSearchResults.ItemsSource = null;
            _workspaceSearchStatusTxt.Text = string.Empty;
        }
    }
}
