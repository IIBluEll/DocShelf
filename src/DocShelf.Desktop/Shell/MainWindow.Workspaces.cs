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
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DocShelf.Core;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const int WORKSPACE_SEARCH_LIMIT = 100;

        private enum WORKSPACE_SEARCH_SCOPE
        {
            FILE_NAME,
            HEADINGS,
            CONTENTS
        }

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

        private sealed record WorkspaceTextMatch(int Line, int Column, string LineText, string Query);

        private sealed record WorkspaceSearchResult(string Path, string Name, string DisplayPath, int NameMatchIndex, int NameMatchLength, WorkspaceTextMatch? TextMatch, SectionReference? Section = null)
        {
            public string Prefix => NameMatchLength == 0 ? Name : Name.Substring(0, NameMatchIndex);
            public string Match => NameMatchLength == 0 ? string.Empty : Name.Substring(NameMatchIndex, NameMatchLength);
            public string Suffix => NameMatchLength == 0 ? string.Empty : Name.Substring(NameMatchIndex + NameMatchLength);
            public bool HasTextMatch => TextMatch is not null;
            public string? Location => TextMatch is { } hit ? AppText.Format("UiWorkspaceSearchLine", hit.Line) : null;
            public string? MatchText => TextMatch is { } hit ? hit.LineText.Substring(hit.Column, hit.Query.Length) : null;
            public string Details => TextMatch is { } hit ? $"{Path}\n{Location} · {hit.LineText}" : Section is { } section ? $"{Path}\n{section.Title}" : Path;
            public string? BeforeMatch => TextMatch is { } hit
                ? (hit.Column > 20 ? "…" : string.Empty) + hit.LineText.Substring(Math.Max(0, hit.Column - 20), Math.Min(hit.Column, 20)) : null;
            public string? AfterMatch => TextMatch is { } hit
                ? hit.LineText.Substring(hit.Column + hit.Query.Length, Math.Min(60, hit.LineText.Length - hit.Column - hit.Query.Length))
                    + (hit.LineText.Length - hit.Column - hit.Query.Length > 60 ? "…" : string.Empty) : null;
        }

        private async void OnWorkspaceSearchResultActioned(object sender , RoutedEventArgs eventArgs)
        {
            if ( sender is Button { DataContext: WorkspaceSearchResult result } && GetWorkspaceFor(result.Path) is { } root )
            {
                await OpenDocument_async(result.Path, root, workspaceMatch: result.TextMatch, section: result.Section);
            }
        }

        private async void OnWorkspaceSearchScopeChangedActioned(object? sender, SelectionChangedEventArgs eventArgs)
        {
            if (!_isClosed && !string.IsNullOrWhiteSpace(_workspaceSearchInput.Text))
            {
                await SearchWorkspaceFiles_async();
            }
        }

        private WORKSPACE_SEARCH_SCOPE GetWorkspaceSearchScope()
        {
            return _workspaceSearchScope.SelectedItem is ComboBoxItem { Tag: string scope } && Enum.TryParse(scope, out WORKSPACE_SEARCH_SCOPE parsed)
                ? parsed : WORKSPACE_SEARCH_SCOPE.FILE_NAME;
        }

        private async Task SearchWorkspaceFiles_async()
        {
            ShowWorkspaceSearchPanel();
            _workspaceSearchCancellation?.Cancel();
            _workspaceSearchResults.ItemsSource = null;

            string query = _workspaceSearchInput.Text?.Trim() ?? string.Empty;
            WORKSPACE_SEARCH_SCOPE scope = GetWorkspaceSearchScope();
            if ( query.Length == 0 || _workspaces.Count == 0 )
            {
                _workspaceSearchStatusTxt.Text = _workspaces.Count == 0
                    ? AppText.Get("UiAddWorkspaceFirst")
                    : AppText.Get("UiEnterWorkspaceQuery");
                return;
            }

            IReadOnlyList<RegisteredWorkspace> workspaces = _workspaces;
            IReadOnlySet<string> exclusions = _workspaceExclusions;
            using var search = new CancellationTokenSource();
            _workspaceSearchCancellation = search;
            _workspaceSearchStatusTxt.Text = AppText.Get("UiSearching");

            try
            {
                var result = await Task.Run(() => FindWorkspaceFiles_async(workspaces, query, scope, exclusions, search.Token), search.Token);
                if ( _isClosed || search.IsCancellationRequested )
                {
                    return;
                }

                _workspaceSearchResults.ItemsSource = result.Matches.Take(WORKSPACE_SEARCH_LIMIT).ToArray();
                _workspaceSearchScroll.Offset = default;

                string status = FormatWorkspaceSearchStatus(result.Matches.Count, scope);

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

        private static string FormatWorkspaceSearchStatus(int count, WORKSPACE_SEARCH_SCOPE scope)
        {
            bool headings = scope == WORKSPACE_SEARCH_SCOPE.HEADINGS;
            return count switch
            {
                0 => AppText.Get(headings ? "UiNoMatchingHeadings" : "UiNoMatchingFiles"),
                > WORKSPACE_SEARCH_LIMIT => AppText.Format(headings ? "UiHeadingSearchLimit" : "UiSearchLimit", WORKSPACE_SEARCH_LIMIT),
                _ => AppText.Format(headings ? "UiHeadingSearchResultCount" : "UiSearchResultCount", count)
            };
        }

        private static async Task<(List<WorkspaceSearchResult> Matches, bool SkippedItem)> FindWorkspaceFiles_async(
            IReadOnlyList<RegisteredWorkspace> workspaces, string query, WORKSPACE_SEARCH_SCOPE scope, IReadOnlySet<string> exclusions, CancellationToken cancellationToken)
        {
            var matches = new List<WorkspaceSearchResult>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<(string Folder, RegisteredWorkspace Workspace)>();
            bool skippedItem = false;

            foreach (RegisteredWorkspace workspace in workspaces.Reverse())
            {
                pending.Push((workspace.Path, workspace));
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
                    children = WorkspaceStore.ListChildren(directory.Folder, directory.Workspace.Path, exclusions);
                }
                catch ( Exception exception ) when ( exception is IOException or UnauthorizedAccessException )
                {
                    skippedItem = true;
                    continue;
                }

                string relativeFolder = Path.GetRelativePath(directory.Workspace.Path, directory.Folder);
                string displayFolder = relativeFolder == "." ? directory.Workspace.DisplayName : $"{directory.Workspace.DisplayName} / {relativeFolder}";
                foreach ( WorkspaceEntry child in children )
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if ( child.IsDirectory )
                    {
                        pending.Push((child.Path, directory.Workspace));
                        continue;
                    }

                    try
                    {
                        if (scope == WORKSPACE_SEARCH_SCOPE.HEADINGS)
                        {
                            if (LocalDocumentPaths.IsPlainText(child.Path))
                            {
                                continue;
                            }
                            var (markdown, _) = await ReadDocumentText_async(child.Path, directory.Workspace.Path, cancellationToken);
                            cancellationToken.ThrowIfCancellationRequested();
                            string displayPath = $"{displayFolder} / {child.Name}";
                            foreach (TocItem heading in MarkdownRenderer.ParseHeadings(markdown))
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                int index = heading.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase);
                                if (index >= 0)
                                {
                                    var section = new SectionReference(heading.Anchor, heading.Title);
                                    matches.Add(new WorkspaceSearchResult(child.Path, heading.Title, displayPath, index, query.Length, null, section));
                                    if (matches.Count > WORKSPACE_SEARCH_LIMIT)
                                    {
                                        return (matches, skippedItem);
                                    }
                                }
                            }
                            continue;
                        }

                        int nameMatchIndex = scope == WORKSPACE_SEARCH_SCOPE.FILE_NAME ? child.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) : -1;
                        WorkspaceTextMatch? textMatch = scope == WORKSPACE_SEARCH_SCOPE.CONTENTS
                            ? await FindWorkspaceText_async(child.Path, directory.Workspace.Path, query, cancellationToken) : null;
                        if (nameMatchIndex >= 0 || textMatch is not null)
                        {
                            matches.Add(new WorkspaceSearchResult(child.Path, child.Name, displayFolder, nameMatchIndex, nameMatchIndex >= 0 ? query.Length : 0, textMatch));
                            if (matches.Count > WORKSPACE_SEARCH_LIMIT)
                            {
                                return (matches, skippedItem);
                            }
                        }
                    }
                    catch ( Exception exception ) when ( exception is IOException or UnauthorizedAccessException or DecoderFallbackException )
                    {
                        skippedItem = true;
                    }
                }
            }

            return (matches, skippedItem);
        }

        private static async Task<WorkspaceTextMatch?> FindWorkspaceText_async(string path, string root, string query, CancellationToken cancellationToken)
        {
            using FileStream stream = LocalDocumentPaths.OpenRead(path, root);
            var (match, _) = await DocumentTextEncoding.Read_async<WorkspaceTextMatch?>(stream, SearchText_async, cancellationToken);
            return match;

            async Task<WorkspaceTextMatch?> SearchText_async(StreamReader reader)
            {
                int lineNumber = 0;
                while (await reader.ReadLineAsync(cancellationToken) is { } line)
                {
                    lineNumber++;
                    int column = DocumentTextEncoding.Validate(line).IndexOf(query, StringComparison.OrdinalIgnoreCase);
                    if (column >= 0)
                    {
                        return new WorkspaceTextMatch(lineNumber, column, line, query);
                    }
                }

                return null;
            }
        }

        private readonly TaskCompletionSource<bool> _startupCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private async void OnWindowLoadedActioned(object sender, RoutedEventArgs eventArgs)
        {
            try
            {
                await InitializeWorkspace_async();
            }
            finally
            {
                _startupCompleted.TrySetResult(true);
            }

            if (!_isClosed && !_userGuideOpened && !File.Exists(USER_GUIDE_MARKER_PATH))
            {
                ShowUserGuide();
            }
        }

        private async Task InitializeWorkspace_async()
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
                if (!_isClosed && !_homeRequested && !IsSidebarPageOpen && _activeDocumentTab is null
                    && _readerSettings.StartupView == STARTUP_VIEW.LAST_DOCUMENT)
                {
                    if (restoredTab is not null && !IsDocumentMissing(restoredTab.Path))
                    {
                        await ActivateDocumentTab_async(restoredTab);
                    }
                    else if (RECENT_DOCUMENTS.FirstOrDefault(entry => !IsDocumentMissing(entry.Path)) is { } recent)
                    {
                        string root = GetWorkspaceFor(recent.Path) ?? Path.GetDirectoryName(recent.Path)!;
                        await OpenDocument_async(recent.Path, root, savedPosition: recent.Position, mode: recent.Mode);
                    }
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

            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = AppText.Get("UiChooseWorkspaceFolder")
            });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path)
            {
                await AddWorkspaceFolder_async(path);
            }
        }

        private async Task AddWorkspaceFolder_async(string path, bool chooseName = true)
        {
            if (_isClosed || _workspaceBusy)
            {
                return;
            }

            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (FindRegisteredWorkspace(root) is not null)
            {
                if (FindWorkspaceRoot(root) is { } existingItem)
                {
                    existingItem.IsExpanded = true;
                    _workspaceTree.SelectedItem = existingItem;
                }
                return;
            }

            var workspace = new RegisteredWorkspace(root);
            if (chooseName)
            {
                var dialog = new WorkspaceNameWindow(workspace, adding: true);
                if (!await dialog.ShowDialog<bool>(this) || _isClosed || _workspaceBusy || FindRegisteredWorkspace(root) is not null)
                {
                    return;
                }
                workspace = workspace with { CustomName = dialog.CustomName };
            }

            await SaveWorkspaces_async(_workspaces.Append(workspace).ToArray(), root);
        }


        private async void OnRenameWorkspaceActioned(object? sender, RoutedEventArgs eventArgs)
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

            var dialog = new WorkspaceNameWindow(workspace);
            if (!await dialog.ShowDialog<bool>(this) || string.Equals(workspace.CustomName, dialog.CustomName, StringComparison.Ordinal))
            {
                return;
            }

            RegisteredWorkspace[] renamed = _workspaces.Select(entry => entry == workspace ? entry with { CustomName = dialog.CustomName } : entry).ToArray();
            await SaveWorkspaces_async(renamed);
        }

        private async void OnRemoveWorkspaceActioned(object? sender, RoutedEventArgs eventArgs)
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
            SynchronizeDocumentUpdateWatchers();
        }

        private async void OnWorkspaceSelectionChangedActioned(object sender, SelectionChangedEventArgs eventArgs)
        {
            if (!_syncingWorkspaceTree && eventArgs.AddedItems.OfType<TreeViewItem>().LastOrDefault() is
                { Tag: WorkspaceEntry { IsDirectory: false } entry }
                && (IsSidebarPageOpen || !string.Equals(entry.Path, CurrentDocumentPath, StringComparison.OrdinalIgnoreCase))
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

        private async void OnEditWorkspaceExclusionsActioned(object? sender, RoutedEventArgs eventArgs)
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
            {};
            if (!await dialog.ShowDialog<bool>(this))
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
