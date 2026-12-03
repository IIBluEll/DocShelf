using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const int RECENT_DOCUMENT_LIMIT = 20;
        public static RoutedCommand OpenLibraryDocumentCommand { get; } = new(nameof(OpenLibraryDocumentCommand), typeof(MainWindow));
        public static RoutedCommand RemoveFavoriteDocumentCommand { get; } = new(nameof(RemoveFavoriteDocumentCommand), typeof(MainWindow));

        private readonly DocumentLibraryStore RECENT_STORE = new("recent.json");
        private readonly DocumentLibraryStore FAVORITES_STORE = new("favorites.json");
        private readonly DocumentLibraryStore STANDALONE_STORE = new("standalone.json");
        private readonly ObservableCollection<DocumentLibraryEntry> RECENT_DOCUMENTS = new();
        private readonly ObservableCollection<DocumentLibraryEntry> FAVORITE_DOCUMENTS = new();
        private readonly ObservableCollection<DocumentLibraryEntry> STANDALONE_DOCUMENTS = new();
        private bool _documentLibraryInitialized;
        private bool _recentDocumentsLoaded;
        private bool _favoriteDocumentsLoaded;
        private bool _standaloneDocumentsLoaded;
        private bool _recentDocumentsDirty;
        private bool _favoriteDocumentsDirty;
        private bool _standaloneDocumentsDirty;
        private bool _recordRecentOnReady;

        private void InitializeDocumentLibrary()
        {
            _favoriteDocumentsList.ItemsSource = FAVORITE_DOCUMENTS;
            CommandBindings.Add(new CommandBinding(OpenLibraryDocumentCommand, OnOpenLibraryDocumentActioned));
            CommandBindings.Add(new CommandBinding(RemoveFavoriteDocumentCommand, OnRemoveFavoriteDocumentActioned));
        }

        private async Task LoadDocumentLibrary_async()
        {
            var lists = await Task.Run(() =>
            {
                DocumentLibraryEntry[]? recent = LoadDocumentList(RECENT_STORE, out _);
                DocumentLibraryEntry[]? favorites = LoadDocumentList(FAVORITES_STORE, out _);
                DocumentLibraryEntry[]? standalone = LoadDocumentList(STANDALONE_STORE, out bool standaloneExists);
                return (Recent: recent, Favorites: favorites, Standalone: standalone, StandaloneExists: standaloneExists);
            });
            if (_isClosed)
            {
                return;
            }

            _documentLibraryInitialized = true;
            _recentDocumentsLoaded = lists.Recent is not null;
            _favoriteDocumentsLoaded = lists.Favorites is not null;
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

            if (lists.Standalone is { } savedStandalone)
            {
                IEnumerable<DocumentLibraryEntry> stored = savedStandalone;
                if (!lists.StandaloneExists)
                {
                    stored = RECENT_DOCUMENTS.Concat(FAVORITE_DOCUMENTS).Where(entry => GetWorkspaceFor(entry.Path) is null);
                    _standaloneDocumentsDirty = true;
                }

                DocumentLibraryEntry[] merged = STANDALONE_DOCUMENTS.Concat(stored)
                    .OrderByDescending(entry => entry.LastOpenedAt).DistinctBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase).ToArray();
                STANDALONE_DOCUMENTS.Clear();
                foreach (DocumentLibraryEntry entry in merged)
                {
                    STANDALONE_DOCUMENTS.Add(entry);
                }
            }

            UpdateDocumentLibraryControls();
            SaveDocumentLibrary();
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

            DocumentLibraryEntry? standalone = FindLibraryEntry(STANDALONE_DOCUMENTS, tab.Path);
            if (standalone is not null || GetWorkspaceFor(tab.Path) is null)
            {
                if (standalone is not null)
                {
                    STANDALONE_DOCUMENTS.Remove(standalone);
                }
                STANDALONE_DOCUMENTS.Insert(0, entry);
                _standaloneDocumentsDirty = true;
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
            _recentDocumentsEmptyTxt.Visibility = RECENT_DOCUMENTS.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            _recentDocumentsEmptyTxt.Text = !_documentLibraryInitialized ? AppText.Get("UiLoading")
                : _recentDocumentsLoaded ? AppText.Get("UiNoRecentDocuments") : AppText.Get("UiRecentDocumentsLoadError");
            _favoriteDocumentsEmptyTxt.Visibility = FAVORITE_DOCUMENTS.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            _favoriteDocumentsEmptyTxt.Text = !_documentLibraryInitialized ? AppText.Get("UiLoading")
                : _favoriteDocumentsLoaded ? AppText.Get("UiNoFavorites") : AppText.Get("UiFavoritesLoadError");

            bool isFavorite = FindLibraryEntry(FAVORITE_DOCUMENTS, CurrentDocumentPath) is not null;
            _toggleFavoriteBtn.IsEnabled = !IsSettingsOrSupportOpen && _favoriteDocumentsLoaded && _readyPage is not null;
            _toggleFavoriteBtn.Content = isFavorite ? "★" : "☆";
            string label = isFavorite ? AppText.Get("UiRemoveCurrentFavorite") : AppText.Get("UiAddFavorite");
            _toggleFavoriteBtn.ToolTip = label;
            AutomationProperties.SetName(_toggleFavoriteBtn, label);
        }

        private async void OnOpenLibraryDocumentActioned(object sender, ExecutedRoutedEventArgs eventArgs)
        {
            if (eventArgs.Parameter is not DocumentLibraryEntry entry)
            {
                return;
            }

            if (!File.Exists(entry.Path))
            {
                SetDocumentStatus(AppText.Format("UiDocumentUnavailable", entry.Path));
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
                    CloseSettingsOrSupport();
                }
                return;
            }

            string root = GetWorkspaceFor(entry.Path) ?? Path.GetDirectoryName(entry.Path)!;
            await OpenDocument_async(entry.Path, root, savedPosition: entry.Position, mode: entry.Mode);
        }

        private void OnRemoveStandaloneDocumentActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (!_standaloneDocumentsLoaded || sender is not FrameworkElement { DataContext: HomeDocumentRow row }
                || FindLibraryEntry(STANDALONE_DOCUMENTS, row.Entry.Path) is not { } entry)
            {
                return;
            }

            STANDALONE_DOCUMENTS.Remove(entry);
            _standaloneDocumentsDirty = true;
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

        private void OnRemoveFavoriteDocumentActioned(object sender, ExecutedRoutedEventArgs eventArgs)
        {
            if (eventArgs.Parameter is DocumentLibraryEntry entry && FindLibraryEntry(FAVORITE_DOCUMENTS, entry.Path) is { } favorite)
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
