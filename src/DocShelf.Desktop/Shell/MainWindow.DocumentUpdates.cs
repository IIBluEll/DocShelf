using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private readonly Dictionary<string, FileSystemWatcher> DOCUMENT_UPDATE_WATCHERS = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> PENDING_DOCUMENT_UPDATES = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> UNREAD_DOCUMENT_UPDATES = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> WORKSPACE_STRUCTURE_CHANGES = new(StringComparer.OrdinalIgnoreCase);
        private readonly DispatcherTimer DOCUMENT_UPDATE_TIMER = new() { Interval = TimeSpan.FromMilliseconds(350) };
        private readonly DispatcherTimer DOCUMENT_UPDATE_NOTICE_TIMER = new() { Interval = TimeSpan.FromSeconds(7) };
        private long _documentUpdateSequence;
        private bool _checkMissingDocuments;
        private string[] _documentUpdateNoticePaths = Array.Empty<string>();

        private void InitializeDocumentUpdates()
        {
            DOCUMENT_UPDATE_TIMER.Tick += OnDocumentUpdateTimerTickActioned;
            DOCUMENT_UPDATE_NOTICE_TIMER.Tick += (_, _) => HideDocumentUpdateNotice();
        }

        private void SynchronizeDocumentUpdateWatchers()
        {
            var folders = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (_readerSettings.AutoRefresh && !_isClosed)
            {
                foreach (RegisteredWorkspace workspace in _workspaces)
                {
                    folders[workspace.Path] = true;
                }
                foreach (DocumentLibraryEntry entry in STANDALONE_DOCUMENTS)
                {
                    if (GetWorkspaceFor(entry.Path) is null && Path.GetDirectoryName(entry.Path) is { } directory)
                    {
                        folders.TryAdd(directory, false);
                    }
                }
            }

            foreach ((string folder, FileSystemWatcher watcher) in DOCUMENT_UPDATE_WATCHERS.ToArray())
            {
                if (!folders.TryGetValue(folder, out bool recursive) || watcher.IncludeSubdirectories != recursive)
                {
                    DOCUMENT_UPDATE_WATCHERS.Remove(folder);
                    watcher.Dispose();
                }
            }

            foreach ((string folder, bool recursive) in folders)
            {
                if (!DOCUMENT_UPDATE_WATCHERS.ContainsKey(folder))
                {
                    WatchDocumentUpdates(folder, recursive);
                }
            }
        }

        private void WatchDocumentUpdates(string folder, bool recursive)
        {
            FileSystemWatcher? watcher = null;
            try
            {
                LocalDocumentPaths.EnsureWithinRoot(folder, folder);
                watcher = new FileSystemWatcher(folder)
                {
                    IncludeSubdirectories = recursive,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                    InternalBufferSize = 32 * 1024
                };
                watcher.Changed += OnDocumentUpdateDetectedActioned;
                watcher.Created += OnDocumentUpdateDetectedActioned;
                watcher.Deleted += OnDocumentUpdateDetectedActioned;
                watcher.Renamed += OnDocumentUpdateDetectedActioned;
                watcher.Error += OnDocumentUpdateWatchErrorActioned;
                watcher.EnableRaisingEvents = true;
                DOCUMENT_UPDATE_WATCHERS.Add(folder, watcher);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or Win32Exception)
            {
                watcher?.Dispose();
            }
        }

        private void OnDocumentUpdateDetectedActioned(object sender, FileSystemEventArgs eventArgs)
        {
            if (sender is not FileSystemWatcher watcher)
            {
                return;
            }

            string path = eventArgs.FullPath;
            string? oldPath = (eventArgs as RenamedEventArgs)?.OldFullPath;
            bool canChangeStructure = eventArgs.ChangeType != WatcherChangeTypes.Changed;
            bool isDocument = LocalDocumentPaths.IsSupportedDocument(path);
            if (!isDocument && !(watcher.IncludeSubdirectories && canChangeStructure)
                && (oldPath is null || !LocalDocumentPaths.IsSupportedDocument(oldPath)))
            {
                return;
            }
            Dispatcher.UIThread.Post(() =>
            {
                if (!IsDocumentUpdateWatcherCurrent(watcher))
                {
                    return;
                }

                bool known = isDocument && IsKnownUpdateDocument(path);
                if (known && eventArgs.ChangeType != WatcherChangeTypes.Deleted)
                {
                    PENDING_DOCUMENT_UPDATES[path] = ++_documentUpdateSequence;
                    DocumentTab? tab = FindDocumentTab(path);
                    _ = QueueDocumentHistory_async(path, tab is null ? GetWorkspaceFor(path) ?? watcher.Path : GetPreviewRoot(tab));
                    if (string.Equals(path, CurrentDocumentPath, StringComparison.OrdinalIgnoreCase) && !IsSettingsOrSupportOpen)
                    {
                        // Ensure the visible reload includes the revision recorded by this watcher.
                        ScheduleRefresh();
                    }
                }
                bool relevantStructure = false;
                if (canChangeStructure)
                {
                    if (watcher.IncludeSubdirectories)
                    {
                        relevantStructure = QueueWorkspaceStructureChange(watcher.Path, path);
                        if (oldPath is not null)
                        {
                            relevantStructure |= QueueWorkspaceStructureChange(watcher.Path, oldPath);
                        }
                    }
                    else
                    {
                        relevantStructure = known || (oldPath is not null && IsKnownUpdateDocument(oldPath));
                    }
                    _checkMissingDocuments |= relevantStructure && eventArgs.ChangeType != WatcherChangeTypes.Created;
                }
                if (!known && !relevantStructure)
                {
                    return;
                }
                DOCUMENT_UPDATE_TIMER.Stop();
                DOCUMENT_UPDATE_TIMER.Start();
            }, DispatcherPriority.Background);
        }

        private bool QueueWorkspaceStructureChange(string watchRoot, string path)
        {
            bool directory = Directory.Exists(path) || WORKSPACE_SNAPSHOTS.Values.Any(snapshot => snapshot.Folders.ContainsKey(path));
            if ((!directory && !LocalDocumentPaths.IsSupportedDocument(path)) || IsExcludedWorkspaceEvent(watchRoot, path, directory))
            {
                return false;
            }
            WORKSPACE_STRUCTURE_CHANGES.Add(path);
            return true;
        }

        private bool IsExcludedWorkspaceEvent(string root, string path, bool directory)
        {
            string[] segments = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return segments.Take(directory ? segments.Length : segments.Length - 1).Any(_workspaceExclusions.Contains);
        }

        private void OnDocumentUpdateWatchErrorActioned(object sender, ErrorEventArgs eventArgs)
        {
            if (sender is FileSystemWatcher watcher)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (IsDocumentUpdateWatcherCurrent(watcher))
                    {
                        if (watcher.IncludeSubdirectories)
                        {
                            QueueWorkspaceTreeRefresh(watcher.Path);
                        }
                        DOCUMENT_UPDATE_WATCHERS.Remove(watcher.Path);
                        watcher.Dispose();
                        SynchronizeDocumentUpdateWatchers();
                        _ = RemoveMissingDocuments_async();
                    }
                }, DispatcherPriority.Background);
            }
        }

        private bool IsDocumentUpdateWatcherCurrent(FileSystemWatcher watcher)
        {
            return !_isClosed && DOCUMENT_UPDATE_WATCHERS.TryGetValue(watcher.Path, out FileSystemWatcher? current) && ReferenceEquals(watcher, current);
        }

        private bool IsKnownUpdateDocument(string path)
        {
            if (GetWorkspaceFor(path) is not { } root)
            {
                return FindLibraryEntry(STANDALONE_DOCUMENTS, path) is not null;
            }

            return IsWorkspaceSnapshotDocument(root, path);
        }

        private bool IsWorkspaceSnapshotDocument(string root, string path)
        {
            return Path.GetDirectoryName(path) is { } directory && WORKSPACE_SNAPSHOTS.TryGetValue(root, out WorkspaceSnapshot? snapshot)
                && snapshot.Folders.TryGetValue(directory, out IReadOnlyList<WorkspaceEntry>? entries)
                && entries.Any(entry => !entry.IsDirectory && string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        private async void OnDocumentUpdateTimerTickActioned(object? sender, EventArgs eventArgs)
        {
            DOCUMENT_UPDATE_TIMER.Stop();
            foreach (string path in WORKSPACE_STRUCTURE_CHANGES)
            {
                foreach (RegisteredWorkspace workspace in _workspaces)
                {
                    string root = workspace.Path;
                    if (!LocalDocumentPaths.IsWithin(root, path))
                    {
                        continue;
                    }

                    bool existsAsDirectory = Directory.Exists(path);
                    bool wasDirectory = WORKSPACE_SNAPSHOTS.TryGetValue(root, out WorkspaceSnapshot? snapshot) && snapshot.Folders.ContainsKey(path);
                    if (IsExcludedWorkspaceEvent(root, path, existsAsDirectory || wasDirectory))
                    {
                        continue;
                    }

                    if (existsAsDirectory || wasDirectory || (LocalDocumentPaths.IsSupportedDocument(path)
                        && File.Exists(path) != IsWorkspaceSnapshotDocument(root, path)))
                    {
                        WORKSPACE_ROOTS_TO_REFRESH.Add(root);
                    }
                }
            }
            WORKSPACE_STRUCTURE_CHANGES.Clear();
            RefreshChangedWorkspaceTrees();
            bool checkMissing = _checkMissingDocuments;
            _checkMissingDocuments = false;
            var changed = new List<string>();
            foreach ((string path, long revision) in PENDING_DOCUMENT_UPDATES.OrderBy(entry => entry.Value).ToArray())
            {
                bool isLocalSave = await IsLocalDocumentSave_async(path);
                if (_isClosed)
                {
                    return;
                }
                if (!PENDING_DOCUMENT_UPDATES.TryGetValue(path, out long currentRevision) || currentRevision != revision)
                {
                    continue;
                }

                PENDING_DOCUMENT_UPDATES.Remove(path);
                if (isLocalSave || !IsKnownUpdateDocument(path) || !File.Exists(path))
                {
                    continue;
                }

                UNREAD_DOCUMENT_UPDATES[path] = revision;
                changed.Add(path);
                if (_pinnedDocumentTab?.Path == path)
                {
                    _ = LoadPinnedDocument_async();
                }
                UpdateWorkspaceDocumentBadge(path);
                if (GetWorkspaceFor(path) is null && FindLibraryEntry(STANDALONE_DOCUMENTS, path) is { } entry)
                {
                    int index = STANDALONE_DOCUMENTS.IndexOf(entry);
                    if (index > 0)
                    {
                        STANDALONE_DOCUMENTS.Move(index, 0);
                        _standaloneDocumentsDirty = true;
                    }
                }
            }
            if (changed.Count > 0)
            {
                UpdateHomeDocumentLists();
                SaveDocumentLibrary();
                _documentUpdateNoticePaths = changed.AsEnumerable().Reverse().Concat(_documentUpdateNoticePaths)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                UpdateDocumentUpdateNotice();
                DOCUMENT_UPDATE_NOTICE_TIMER.Stop();
                DOCUMENT_UPDATE_NOTICE_TIMER.Start();
            }
            if (checkMissing)
            {
                await RemoveMissingDocuments_async();
            }
        }

        private async Task<bool> IsLocalDocumentSave_async(string path)
        {
            if (!LOCAL_DOCUMENT_SAVES.TryGetValue(path, out var save))
            {
                return false;
            }

            try
            {
                string currentHash = await MarkdownEditFile.ReadHash_async(path, save.Root);
                if (!LOCAL_DOCUMENT_SAVES.TryGetValue(path, out var currentSave))
                {
                    return false;
                }
                if (currentSave.Hash == currentHash)
                {
                    return true;
                }
                if (currentSave == save)
                {
                    LOCAL_DOCUMENT_SAVES.Remove(path);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }

            return false;
        }

        private long? GetDocumentUpdateRevision(string path)
        {
            return PENDING_DOCUMENT_UPDATES.TryGetValue(path, out long revision)
                || UNREAD_DOCUMENT_UPDATES.TryGetValue(path, out revision) ? revision : null;
        }

        private void ConfirmVisibleDocumentUpdate()
        {
            if (IsSettingsOrSupportOpen || IsDocumentReviewOpen || _readyPage is not { DocumentUpdateRevision: long revision } page)
            {
                return;
            }

            string path = page.DocumentPath;
            if (PENDING_DOCUMENT_UPDATES.TryGetValue(path, out long pendingRevision) && pendingRevision <= revision)
            {
                PENDING_DOCUMENT_UPDATES.Remove(path);
            }
            if (UNREAD_DOCUMENT_UPDATES.TryGetValue(path, out long unreadRevision) && unreadRevision <= revision)
            {
                UNREAD_DOCUMENT_UPDATES.Remove(path);
                UpdateWorkspaceDocumentBadge(path);
                UpdateDocumentUpdateNotice();
            }
        }

        private void ForgetUntrackedDocumentUpdates()
        {
            foreach (string path in UNREAD_DOCUMENT_UPDATES.Keys.Where(path => !IsKnownUpdateDocument(path)).ToArray())
            {
                UNREAD_DOCUMENT_UPDATES.Remove(path);
                UpdateWorkspaceDocumentBadge(path);
            }
            UpdateDocumentUpdateNotice();
        }

        private void UpdateDocumentUpdateNotice()
        {
            _documentUpdateNoticePaths = _documentUpdateNoticePaths.Where(UNREAD_DOCUMENT_UPDATES.ContainsKey).ToArray();
            if (_documentUpdateNoticePaths.Length == 0)
            {
                HideDocumentUpdateNotice();
                return;
            }

            string name = Path.GetFileName(_documentUpdateNoticePaths[0]);
            string label = _documentUpdateNoticePaths.Length == 1 ? AppText.Format("UiDocumentUpdated", name)
                : AppText.Format("UiDocumentsUpdated", name, _documentUpdateNoticePaths.Length - 1);
            _documentUpdateNoticeTxt.Text = label;
            ToolTip.SetTip(_documentUpdateNoticeBtn, label);
            AutomationProperties.SetName(_documentUpdateNoticeBtn, label);
            _documentUpdateNoticeBtn.IsVisible = true;
        }

        private void HideDocumentUpdateNotice()
        {
            DOCUMENT_UPDATE_NOTICE_TIMER.Stop();
            _documentUpdateNoticePaths = Array.Empty<string>();
            _documentUpdateNoticeBtn.IsVisible = false;
        }

        private async void OnOpenDocumentUpdateActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_documentUpdateNoticePaths.FirstOrDefault() is { } path)
            {
                if (IsDocumentMissing(path))
                {
                    await ShowMissingDocument_async(path);
                    return;
                }

                _requestedReviewPath = path;
                if (string.Equals(path, CurrentDocumentPath, StringComparison.OrdinalIgnoreCase))
                {
                    if (IsDocumentReviewOpen)
                    {
                        ClearOpenDocumentReview();
                        UpdateDocumentControls();
                    }
                    await ConfirmActiveDocumentUpdate_async();
                }
                else if (FindDocumentTab(path) is { } tab)
                {
                    await ActivateDocumentTab_async(tab);
                }
                else if (FindLibraryEntry(STANDALONE_DOCUMENTS, path) is { } entry && GetWorkspaceFor(path) is null)
                {
                    await OpenDocument_async(path, Path.GetDirectoryName(path), savedPosition: entry.Position, mode: entry.Mode);
                }
                else
                {
                    await OpenDocument_async(path, GetWorkspaceFor(path));
                }
            }
        }

        private Task ConfirmActiveDocumentUpdate_async()
        {
            CloseSettingsOrSupport();
            if (IsDocumentReviewOpen || CurrentDocumentPath is not { } path
                || (!UNREAD_DOCUMENT_UPDATES.ContainsKey(path) && !PENDING_DOCUMENT_UPDATES.ContainsKey(path)))
            {
                return Task.CompletedTask;
            }

            return RefreshDocument_async();
        }
    }
}
