using Avalonia.Automation;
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
using DocShelf.Core;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const int RECENT_DOCUMENT_LIMIT = 20;

        private readonly DocumentLibraryStore RECENT_STORE = new("recent.json");
        private readonly DocumentLibraryStore FAVORITES_STORE = new("favorites.json");
        private readonly DocumentLibraryStore SECTION_FAVORITES_STORE = new("section-favorites.json", sectionFavorites: true);
        private readonly DocumentLibraryStore STANDALONE_STORE = new("standalone.json");
        private readonly ObservableCollection<DocumentLibraryEntry> RECENT_DOCUMENTS = new();
        private readonly ObservableCollection<DocumentLibraryEntry> FAVORITE_DOCUMENTS = new();
        private readonly ObservableCollection<DocumentLibraryEntry> SECTION_FAVORITES = new();
        private readonly ObservableCollection<DocumentLibraryEntry> STANDALONE_DOCUMENTS = new();
        private bool _documentLibraryInitialized;
        private bool _recentDocumentsLoaded;
        private bool _favoriteDocumentsLoaded;
        private bool _sectionFavoritesLoaded;
        private bool _standaloneDocumentsLoaded;
        private bool _recentDocumentsDirty;
        private bool _favoriteDocumentsDirty;
        private bool _sectionFavoritesDirty;
        private bool _standaloneDocumentsDirty;
        private bool _recordRecentOnReady;

        private void InitializeDocumentLibrary()
        {
            _favoriteDocumentsList.ItemsSource = FAVORITE_DOCUMENTS;
            _sectionFavoritesList.ItemsSource = SECTION_FAVORITES;
        }

        private async Task LoadDocumentLibrary_async()
        {
            var lists = await Task.Run(() =>
            {
                DocumentLibraryEntry[]? recent = LoadDocumentList(RECENT_STORE, out _);
                DocumentLibraryEntry[]? favorites = LoadDocumentList(FAVORITES_STORE, out _);
                DocumentLibraryEntry[]? loadedSections = LoadDocumentList(SECTION_FAVORITES_STORE, out _);
                DocumentLibraryEntry[]? standalone = LoadDocumentList(STANDALONE_STORE, out bool standaloneExists);
                return (Recent: recent, Favorites: favorites, SectionFavorites: loadedSections, Standalone: standalone, StandaloneExists: standaloneExists);
            });
            if (_isClosed)
            {
                return;
            }

            _documentLibraryInitialized = true;
            _recentDocumentsLoaded = lists.Recent is not null;
            _favoriteDocumentsLoaded = lists.Favorites is not null;
            _sectionFavoritesLoaded = lists.SectionFavorites is not null;
            _standaloneDocumentsLoaded = lists.Standalone is not null;
            if (lists.Recent is not null)
            {
                DocumentLibraryEntry[] recent = RECENT_DOCUMENTS.Concat(lists.Recent)
                    .OrderByDescending(entry => entry.LastOpenedAt).DistinctBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
                    .Take(RECENT_DOCUMENT_LIMIT).ToArray();
                RECENT_DOCUMENTS.Clear();
                foreach (DocumentLibraryEntry entry in recent)
                {
                    RECENT_DOCUMENTS.Add(entry);
                }
            }

            if (lists.Favorites is not null)
            {
                foreach (DocumentLibraryEntry entry in lists.Favorites.OrderByDescending(entry => entry.AddedAt))
                {
                    DocumentLibraryEntry? recent = FindLibraryEntry(RECENT_DOCUMENTS, entry.Path);
                    DocumentLibraryEntry current = recent is not null && recent.LastOpenedAt > entry.LastOpenedAt
                        ? entry with { LastOpenedAt = recent.LastOpenedAt, Position = recent.Position, Mode = recent.Mode }
                        : entry;
                    FAVORITE_DOCUMENTS.Add(current);
                    _favoriteDocumentsDirty |= current != entry;
                }
            }

            if (lists.SectionFavorites is { } sectionFavorites)
            {
                foreach (DocumentLibraryEntry favorite in sectionFavorites.OrderByDescending(entry => entry.AddedAt))
                {
                    SECTION_FAVORITES.Add(favorite);
                }
                RefreshOutlineSectionFavorites();
            }

            if (lists.Standalone is { } savedStandalone)
            {
                IEnumerable<DocumentLibraryEntry> stored = savedStandalone;
                if (!lists.StandaloneExists)
                {
                    stored = RECENT_DOCUMENTS.Concat(FAVORITE_DOCUMENTS).Where(entry => GetWorkspaceFor(entry.Path) is null);
                    _standaloneDocumentsDirty = true;
                }

                DocumentLibraryEntry[] storedEntries = stored.DistinctBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase).ToArray();
                var storedPaths = storedEntries.Select(entry => entry.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var openedEntries = STANDALONE_DOCUMENTS.ToDictionary(entry => entry.Path, StringComparer.OrdinalIgnoreCase);
                DocumentLibraryEntry[] merged = STANDALONE_DOCUMENTS.Where(entry => !storedPaths.Contains(entry.Path))
                    .Concat(storedEntries.Select(entry => openedEntries.TryGetValue(entry.Path, out DocumentLibraryEntry? opened)
                        && opened.LastOpenedAt > entry.LastOpenedAt ? opened : entry)).ToArray();
                STANDALONE_DOCUMENTS.Clear();
                foreach (DocumentLibraryEntry entry in merged)
                {
                    STANDALONE_DOCUMENTS.Add(entry);
                }
            }

            UpdateDocumentLibraryControls();
            SynchronizeDocumentUpdateWatchers();
            SaveDocumentLibrary();
            await RemoveMissingDocuments_async();
            if (_isClosed)
            {
                return;
            }

            string[] standalonePaths = STANDALONE_DOCUMENTS.Select(entry => entry.Path).ToArray();
            var token = LIBRARY_BASELINE_CANCELLATION.Token;
            try
            {
                await Task.Run(() => InitializeDocumentBaselines_async(standalonePaths, workspaceRoot: null, token), token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
        }

        private static DocumentLibraryEntry[]? LoadDocumentList(DocumentLibraryStore store, out bool exists)
        {
            try
            {
                return store.Load(out exists);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                exists = true;
                Trace.TraceWarning(AppText.Get("UiLoadDocumentListLog"), exception.Message);
                return null;
            }
        }

        private static DocumentLibraryEntry? FindLibraryEntry(ObservableCollection<DocumentLibraryEntry> entries, string? path)
        {
            return entries.FirstOrDefault(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        private void RecordDocumentOpened(DocumentTab tab)
        {
            if (IsQuickStartDocument(tab.Path))
            {
                return;
            }

            DateTimeOffset openedAt = DateTimeOffset.UtcNow;
            if (FindLibraryEntry(RECENT_DOCUMENTS, tab.Path) is { } previous)
            {
                RECENT_DOCUMENTS.Remove(previous);
            }

            var entry = new DocumentLibraryEntry(tab.Path, openedAt, tab.Position, tab.Mode);
            RECENT_DOCUMENTS.Insert(0, entry);
            if (RECENT_DOCUMENTS.Count > RECENT_DOCUMENT_LIMIT)
            {
                RECENT_DOCUMENTS.RemoveAt(RECENT_DOCUMENTS.Count - 1);
            }
            _recentDocumentsDirty = true;

            if (FindLibraryEntry(STANDALONE_DOCUMENTS, tab.Path) is { } standalone)
            {
                STANDALONE_DOCUMENTS[STANDALONE_DOCUMENTS.IndexOf(standalone)] = entry;
                _standaloneDocumentsDirty = true;
            }
            else if (GetWorkspaceFor(tab.Path) is null)
            {
                STANDALONE_DOCUMENTS.Insert(0, entry);
                _standaloneDocumentsDirty = true;
                SynchronizeDocumentUpdateWatchers();
            }

            if (FindLibraryEntry(FAVORITE_DOCUMENTS, tab.Path) is { } favorite)
            {
                FAVORITE_DOCUMENTS[FAVORITE_DOCUMENTS.IndexOf(favorite)] = favorite with
                {
                    LastOpenedAt = openedAt,
                    Position = tab.Position,
                    Mode = tab.Mode
                };
                _favoriteDocumentsDirty = true;
            }

            SaveDocumentLibrary();
        }

        private void RememberDocumentReadingPosition(DocumentTab? tab)
        {
            if (tab is not { HasRendered: true })
            {
                return;
            }

            _recentDocumentsDirty |= UpdateLibraryPosition(RECENT_DOCUMENTS, tab);
            _favoriteDocumentsDirty |= UpdateLibraryPosition(FAVORITE_DOCUMENTS, tab);
            _standaloneDocumentsDirty |= UpdateLibraryPosition(STANDALONE_DOCUMENTS, tab);
        }

        private static bool UpdateLibraryPosition(ObservableCollection<DocumentLibraryEntry> entries, DocumentTab tab)
        {
            if (FindLibraryEntry(entries, tab.Path) is not { } entry || (entry.Position == tab.Position && entry.Mode == tab.Mode))
            {
                return false;
            }

            entries[entries.IndexOf(entry)] = entry with { Position = tab.Position, Mode = tab.Mode };
            return true;
        }

        private void UpdateDocumentLibraryControls()
        {
            UpdateHomeDocumentLists();
            _recentDocumentsEmptyTxt.IsVisible = RECENT_DOCUMENTS.Count == 0;
            _recentDocumentsEmptyTxt.Text = !_documentLibraryInitialized ? AppText.Get("UiLoading")
                : _recentDocumentsLoaded ? AppText.Get("UiNoRecentDocuments") : AppText.Get("UiRecentDocumentsLoadError");
            _favoriteDocumentsEmptyTxt.IsVisible = FAVORITE_DOCUMENTS.Count == 0;
            _favoriteDocumentsEmptyTxt.Text = !_documentLibraryInitialized ? AppText.Get("UiLoading")
                : _favoriteDocumentsLoaded ? AppText.Get("UiNoFavorites") : AppText.Get("UiFavoritesLoadError");
            _sectionFavoritesEmptyTxt.IsVisible = SECTION_FAVORITES.Count == 0;
            _sectionFavoritesEmptyTxt.Text = !_documentLibraryInitialized ? AppText.Get("UiLoading")
                : _sectionFavoritesLoaded ? AppText.Get("UiNoSectionFavorites") : AppText.Get("UiSectionFavoritesLoadError");

            bool isFavorite = FindLibraryEntry(FAVORITE_DOCUMENTS, CurrentDocumentPath) is not null;
            _toggleFavoriteBtn.IsEnabled = !IsSettingsOrSupportOpen && _favoriteDocumentsLoaded && _readyPage is not null;
            _toggleFavoriteBtn.Content = isFavorite ? "★" : "☆";
            string label = isFavorite ? AppText.Get("UiRemoveCurrentFavorite") : AppText.Get("UiAddFavorite");
            ToolTip.SetTip(_toggleFavoriteBtn, label);
            AutomationProperties.SetName(_toggleFavoriteBtn, label);
        }

        private async void OnOpenLibraryDocumentActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (((sender as Button)?.CommandParameter ?? (sender as MenuItem)?.CommandParameter) is not DocumentLibraryEntry entry)
            {
                return;
            }

            if (IsDocumentMissing(entry.Path))
            {
                await ShowMissingDocument_async(entry.Path);
                return;
            }

            if (entry.Section is { } section)
            {
                string sectionRoot = GetWorkspaceFor(entry.Path) ?? Path.GetDirectoryName(entry.Path)!;
                await OpenDocument_async(entry.Path, sectionRoot, section: section);
                return;
            }

            if (FindDocumentTab(entry.Path) is { } tab)
            {
                if (tab != _activeDocumentTab || _readyPage is null)
                {
                    await ActivateDocumentTab_async(tab);
                }
                else
                {
                    await ConfirmActiveDocumentUpdate_async();
                }
                return;
            }

            string root = GetWorkspaceFor(entry.Path) ?? Path.GetDirectoryName(entry.Path)!;
            await OpenDocument_async(entry.Path, root, savedPosition: entry.Position, mode: entry.Mode);
        }

        private void OnRemoveStandaloneDocumentActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (!_standaloneDocumentsLoaded || sender is not Control { DataContext: HomeDocumentRow row }
                || FindLibraryEntry(STANDALONE_DOCUMENTS, row.Entry.Path) is not { } entry)
            {
                return;
            }

            STANDALONE_DOCUMENTS.Remove(entry);
            _standaloneDocumentsDirty = true;
            ForgetUntrackedDocumentUpdates();
            SynchronizeDocumentUpdateWatchers();
            UpdateHomeDocumentLists();
            SaveDocumentLibrary();
        }

        private void OnToggleFavoriteDocumentActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (IsSettingsOrSupportOpen || !_favoriteDocumentsLoaded || _activeDocumentTab is not { } tab || _readyPage is null)
            {
                return;
            }

            if (FindLibraryEntry(FAVORITE_DOCUMENTS, tab.Path) is { } favorite)
            {
                RemoveFavoriteDocument(favorite);
                return;
            }

            DateTimeOffset addedAt = DateTimeOffset.UtcNow;
            DateTimeOffset openedAt = FindLibraryEntry(RECENT_DOCUMENTS, tab.Path)?.LastOpenedAt ?? addedAt;
            FAVORITE_DOCUMENTS.Insert(0, new DocumentLibraryEntry(tab.Path, openedAt, tab.Position, tab.Mode, addedAt));
            _favoriteDocumentsDirty = true;
            UpdateDocumentLibraryControls();
            SaveDocumentLibrary();
        }

        private void OnRemoveFavoriteDocumentMenuActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (((sender as Button)?.CommandParameter ?? (sender as MenuItem)?.CommandParameter) is DocumentLibraryEntry entry && FindLibraryEntry(FAVORITE_DOCUMENTS, entry.Path) is { } favorite)
            {
                RemoveFavoriteDocument(favorite);
            }
        }

        private void RemoveFavoriteDocument(DocumentLibraryEntry favorite)
        {
            FAVORITE_DOCUMENTS.Remove(favorite);
            _favoriteDocumentsDirty = true;
            UpdateDocumentLibraryControls();
            SaveDocumentLibrary();
        }

        private DocumentLibraryEntry? FindSectionFavorite(string path, string anchor)
        {
            return SECTION_FAVORITES.FirstOrDefault(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase) && entry.Section?.Anchor == anchor);
        }

        private void OnToggleSectionFavoriteActioned(object? sender, RoutedEventArgs eventArgs)
        {
            if (!_sectionFavoritesLoaded || IsSettingsOrSupportOpen || IsDocumentReviewOpen || _readyPage is not { } page
                || IsQuickStartDocument(page.DocumentPath) || sender is not MenuItem { CommandParameter: TocItem heading }
                || !OUTLINE_NODES.TryGetValue(heading.Anchor, out OutlineNode? node) || !ReferenceEquals(node.Heading, heading))
            {
                return;
            }

            if (FindSectionFavorite(page.DocumentPath, heading.Anchor) is { } favorite)
            {
                SECTION_FAVORITES.Remove(favorite);
            }
            else
            {
                var section = new SectionReference(heading.Anchor, heading.Title);
                DateTimeOffset now = DateTimeOffset.UtcNow;
                SECTION_FAVORITES.Insert(0, new DocumentLibraryEntry(page.DocumentPath, now, Position: null, AddedAt: now, Section: section));
                _favoritesExpander.IsExpanded = true;
            }
            UpdateSectionFavorites();
        }

        private void OnRemoveSectionFavoriteActioned(object? sender, RoutedEventArgs eventArgs)
        {
            if (_sectionFavoritesLoaded && sender is Button { CommandParameter: DocumentLibraryEntry favorite } && SECTION_FAVORITES.Remove(favorite))
            {
                UpdateSectionFavorites();
            }
        }

        private void UpdateSectionFavorites()
        {
            _sectionFavoritesDirty = true;
            RefreshOutlineSectionFavorites();
            UpdateDocumentLibraryControls();
            SaveDocumentLibrary();
        }

        private void SaveDocumentLibrary()
        {
            if (_recentDocumentsLoaded && _recentDocumentsDirty)
            {
                _recentDocumentsDirty = !TrySaveDocumentList(RECENT_STORE, RECENT_DOCUMENTS, AppText.Get("UiRecentList"));
            }

            if (_favoriteDocumentsLoaded && _favoriteDocumentsDirty)
            {
                _favoriteDocumentsDirty = !TrySaveDocumentList(FAVORITES_STORE, FAVORITE_DOCUMENTS, AppText.Get("UiFavorites"));
            }

            if (_sectionFavoritesLoaded && _sectionFavoritesDirty)
            {
                _sectionFavoritesDirty = !TrySaveDocumentList(SECTION_FAVORITES_STORE, SECTION_FAVORITES, AppText.Get("UiSectionFavorites"));
            }

            if (_standaloneDocumentsLoaded && _standaloneDocumentsDirty)
            {
                _standaloneDocumentsDirty = !TrySaveDocumentList(STANDALONE_STORE, STANDALONE_DOCUMENTS, AppText.Get("UiStandaloneDocuments"));
            }
        }

        private bool TrySaveDocumentList(DocumentLibraryStore store, ObservableCollection<DocumentLibraryEntry> entries, string label)
        {
            try
            {
                store.Save(entries.ToArray());
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (!_isClosed)
                {
                    SetDocumentStatus(AppText.Format("UiSaveDocumentListError", label, exception.Message));
                }
                Trace.TraceWarning(AppText.Get("UiSaveDocumentListLog"), label, exception.Message);
                return false;
            }
        }
    }
}
