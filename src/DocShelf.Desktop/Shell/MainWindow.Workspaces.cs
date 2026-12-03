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

        private IReadOnlyList<RegisteredWorkspace> _workspaces = Array.Empty<RegisteredWorkspace>();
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
            if ( query.Length == 0 || _workspaces.Count == 0 )
            {
                _workspaceSearchStatusTxt.Text = _workspaces.Count == 0
                    ? AppText.Get("UiAddWorkspaceFirst")
                    : AppText.Get("UiEnterWorkspaceQuery");
                return;
            }

            string[] roots = _workspaces.Select(workspace => workspace.Path).ToArray();
            IReadOnlySet<string> exclusions = _workspaceExclusions;
            using var search = new CancellationTokenSource();
            _workspaceSearchCancellation = search;
            _workspaceSearchStatusTxt.Text = AppText.Get("UiSearching");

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
                    0 => AppText.Get("UiNoMatchingFiles"),
                    > WORKSPACE_SEARCH_LIMIT => AppText.Format("UiSearchLimit", WORKSPACE_SEARCH_LIMIT),
                    _ => AppText.Format("UiSearchResultCount", result.Matches.Count)
                };

                _workspaceSearchStatusTxt.Text = result.SkippedItem
                    ? AppText.Format("UiSearchSkipped", status)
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

                _workspaces = await WORKSPACE_STORE.Load_async();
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
                SetDocumentStatus(AppText.Format("UiLoadWorkspacesError", exception.Message));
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
                if (!_isClosed && !_homeRequested && !IsSettingsOrSupportOpen && _activeDocumentTab is null && restoredTab is not null)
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
                SetDocumentStatus(AppText.Get("UiOneDocumentPath"));
                return;
            }

            string path = arguments[1];
            if ( !LocalDocumentPaths.IsSupportedDocument(path) )
            {
                SetDocumentStatus(AppText.Get("UiChooseSupportedDocument"));
                return;
            }

            if ( !File.Exists(path) )
            {
                SetDocumentStatus(AppText.Format("UiFileUnavailable", path));
                return;
            }

            await OpenDocument_async(path);
        }

        private async void OnAddWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            await ChooseWorkspaceFolder_async();
        }

        private async Task ChooseWorkspaceFolder_async()
        {
            if (_isClosed || _workspaceBusy)
            {
                return;
            }

            var picker = new OpenFolderDialog { Title = AppText.Get("UiChooseWorkspaceFolder") };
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
            if (FindRegisteredWorkspace(root) is not null)
            {
                if (FindWorkspaceRoot(root) is { } existingItem)
                {
                    existingItem.IsExpanded = true;
                    existingItem.IsSelected = true;
                }
                return Task.CompletedTask;
            }

            return SaveWorkspaces_async(_workspaces.Append(new RegisteredWorkspace(root)).ToArray(), root);
        }

        private void OnWorkspaceContextMenuOpeningActioned(object sender, ContextMenuEventArgs eventArgs)
        {
            if (_workspaceBusy)
            {
                eventArgs.Handled = true;
                return;
            }

            var element = eventArgs.OriginalSource as DependencyObject;
            while (element is not null && element is not TreeViewItem && !ReferenceEquals(element, _workspaceTree))
            {
                element = GetHitParent(element);
            }
            if (element is TreeViewItem { Tag: WorkspaceEntry { IsRoot: true } entry, ContextMenu: { } menu })
            {
                menu.DataContext = entry;
            }
            else
            {
                eventArgs.Handled = true;
            }
        }

        private async void OnRenameWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (sender is MenuItem { CommandParameter: string path })
            {
                await RenameWorkspace_async(path);
            }
        }

        private async Task RenameWorkspace_async(string path)
        {
            if (_isClosed || _workspaceBusy || FindRegisteredWorkspace(path) is not { } workspace)
            {
                return;
            }

            var dialog = new WorkspaceNameWindow(workspace) { Owner = this };
            if (dialog.ShowDialog() != true || string.Equals(workspace.CustomName, dialog.CustomName, StringComparison.Ordinal))
            {
                return;
            }

            RegisteredWorkspace[] renamed = _workspaces.Select(entry => entry == workspace ? entry with { CustomName = dialog.CustomName } : entry).ToArray();
            await SaveWorkspaces_async(renamed);
        }

        private async void OnRemoveWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (sender is MenuItem { CommandParameter: string path })
            {
                await RemoveWorkspace_async(path);
            }
        }

        private Task RemoveWorkspace_async(string path)
        {
            return SaveWorkspaces_async(_workspaces.Where(workspace => !string.Equals(workspace.Path, path, StringComparison.OrdinalIgnoreCase)).ToArray());
        }

        private async Task SaveWorkspaces_async(IReadOnlyList<RegisteredWorkspace> workspaces, string? expandPath = null)
        {
            if (_isClosed || _workspaceBusy)
            {
                return;
            }

            SetWorkspaceBusy(true);
            try
            {
                bool pathsChanged = !_workspaces.Select(workspace => workspace.Path)
                    .SequenceEqual(workspaces.Select(workspace => workspace.Path), StringComparer.OrdinalIgnoreCase);
                await WORKSPACE_STORE.Save_async(workspaces);
                if (_isClosed)
                {
                    return;
                }

                string? previousBoundary = pathsChanged && CurrentDocumentPath is { } currentPath ? GetWorkspaceFor(currentPath) : null;
                _workspaces = workspaces;
                RebuildWorkspaceTree(expandPath, refreshSnapshots: pathsChanged);
                UpdateBreadcrumb();
                if (!pathsChanged)
                {
                    return;
                }

                ResetWorkspaceSearchResults();
                if (CurrentDocumentPath is { } path && !string.Equals(previousBoundary, GetWorkspaceFor(path), StringComparison.OrdinalIgnoreCase))
                {
                    await RefreshDocument_async();
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                SetDocumentStatus(AppText.Format("UiSaveWorkspacesError", exception.Message));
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
            RefreshWorkspaceSnapshots(refreshExisting: true);
        }

        private async void OnWorkspaceSelectionChangedActioned(object sender, RoutedPropertyChangedEventArgs<object> eventArgs)
        {
            if (!_syncingWorkspaceTree && eventArgs.NewValue is TreeViewItem { Tag: WorkspaceEntry { IsDirectory: false } entry }
                && (IsSettingsOrSupportOpen || !string.Equals(entry.Path, CurrentDocumentPath, StringComparison.OrdinalIgnoreCase))
                && GetWorkspaceFor(entry.Path) is { } root)
            {
                await OpenDocument_async(entry.Path, root);
            }
        }

        private string? GetWorkspaceFor(string path)
        {
            return _workspaces.Select(workspace => workspace.Path).Where(root => LocalDocumentPaths.IsWithin(root, path))
                .OrderByDescending(root => root.Length).FirstOrDefault();
        }

        private RegisteredWorkspace? FindRegisteredWorkspace(string path)
        {
            return _workspaces.FirstOrDefault(workspace => string.Equals(workspace.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        private void SetWorkspaceBusy(bool busy)
        {
            _workspaceBusy = busy;
            UpdateWorkspaceButtons();
        }

        private void UpdateWorkspaceButtons()
        {
            bool scanning = _workspaceScanCancellation is not null;
            _addWorkspaceBtn.IsEnabled = !_workspaceBusy;
            _homeAddWorkspaceBtn.IsEnabled = !_workspaceBusy;
            _refreshWorkspaceBtn.IsEnabled = !_workspaceBusy && !scanning && _workspaces.Count > 0;
            _refreshWorkspaceBtn.Content = scanning ? "…" : "↻";
            _settingsView?.SetWorkspaces(_workspaces, _workspaceBusy);
        }

        private async Task LoadWorkspaceExclusions_async()
        {
            try
            {
                _workspaceExclusions = await WORKSPACE_STORE.LoadExclusions_async();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                SetDocumentStatus(AppText.Get("UiExclusionsLoadError"));
            }
        }

        private async void OnEditWorkspaceExclusionsActioned(object sender, RoutedEventArgs eventArgs)
        {
            await EditWorkspaceExclusions_async();
        }

        private async Task EditWorkspaceExclusions_async()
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
                RefreshWorkspaceSnapshots(refreshExisting: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                SetDocumentStatus(AppText.Format("UiSaveExclusionsError", exception.Message));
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
