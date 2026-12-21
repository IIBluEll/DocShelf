using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private Window? _missingDocumentWarning;

        private static bool IsDocumentMissing(string path)
        {
            try
            {
                return (File.GetAttributes(path) & FileAttributes.Directory) != 0;
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return false;
            }
        }

        private async Task RemoveMissingDocuments_async(string? requestedPath = null)
        {
            WorkspaceSearchResult[] results = _workspaceSearchResults.ItemsSource as WorkspaceSearchResult[] ?? Array.Empty<WorkspaceSearchResult>();
            string[] missing = DOCUMENT_TABS.Select(tab => tab.Path)
                .Concat(STANDALONE_DOCUMENTS.Select(entry => entry.Path))
                .Concat(FAVORITE_DOCUMENTS.Select(entry => entry.Path))
                .Concat(SECTION_FAVORITES.Select(entry => entry.Path))
                .Concat(RECENT_DOCUMENTS.Select(entry => entry.Path))
                .Concat(results.Select(result => result.Path))
                .Concat(requestedPath is null ? Array.Empty<string>() : new[] { requestedPath })
                .Distinct(StringComparer.OrdinalIgnoreCase).Where(IsDocumentMissing).ToArray();
            if (_isClosed || missing.Length == 0)
            {
                return;
            }

            var paths = missing.ToHashSet(StringComparer.OrdinalIgnoreCase);
            int activeIndex = _activeDocumentTab is { } active && paths.Contains(active.Path) ? DOCUMENT_TABS.IndexOf(active) : -1;
            _syncingDocumentControls = true;
            try
            {
                for (int index = DOCUMENT_TABS.Count - 1; index >= 0; index--)
                {
                    if (paths.Contains(DOCUMENT_TABS[index].Path))
                    {
                        DOCUMENT_TABS.RemoveAt(index);
                    }
                }
            }
            finally
            {
                _syncingDocumentControls = false;
            }
            CLOSED_DOCUMENT_TABS.RemoveAll(entry => paths.Contains(entry.Tab.Path));
            for (int index = SECTION_FAVORITES.Count - 1; index >= 0; index--)
            {
                if (paths.Contains(SECTION_FAVORITES[index].Path))
                {
                    SECTION_FAVORITES.RemoveAt(index);
                    _sectionFavoritesDirty = true;
                }
            }
            foreach (string path in missing)
            {
                if (FindLibraryEntry(STANDALONE_DOCUMENTS, path) is { } standalone)
                {
                    STANDALONE_DOCUMENTS.Remove(standalone);
                    _standaloneDocumentsDirty = true;
                }
                if (FindLibraryEntry(FAVORITE_DOCUMENTS, path) is { } favorite)
                {
                    FAVORITE_DOCUMENTS.Remove(favorite);
                    _favoriteDocumentsDirty = true;
                }
                if (FindLibraryEntry(RECENT_DOCUMENTS, path) is { } recent)
                {
                    RECENT_DOCUMENTS.Remove(recent);
                    _recentDocumentsDirty = true;
                }
                UNREAD_DOCUMENT_UPDATES.Remove(path);
                PENDING_DOCUMENT_UPDATES.Remove(path);
                LOCAL_DOCUMENT_SAVES.Remove(path);
            }

            if (results.Any(result => paths.Contains(result.Path)))
            {
                WorkspaceSearchResult[] remaining = results.Where(result => !paths.Contains(result.Path)).ToArray();
                _workspaceSearchResults.ItemsSource = remaining;
                _workspaceSearchStatusTxt.Text = FormatWorkspaceSearchStatus(remaining.Length, GetWorkspaceSearchScope());
            }
            UpdateDocumentUpdateNotice();
            SynchronizeDocumentUpdateWatchers();
            SaveDocumentLibrary();

            if (activeIndex >= 0 && DOCUMENT_TABS.Count > 0 && !IsSettingsOrSupportOpen)
            {
                await ActivateDocumentTab_async(DOCUMENT_TABS[Math.Min(activeIndex, DOCUMENT_TABS.Count - 1)]);
            }
            else if (activeIndex >= 0)
            {
                ClearActiveDocument();
            }
            else
            {
                UpdateDocumentControls();
                UpdateDocumentLibraryControls();
            }
        }

        private async Task ShowMissingDocument_async(string path)
        {
            await RemoveMissingDocuments_async(path);
            if (GetWorkspaceFor(path) is { } root)
            {
                QueueWorkspaceTreeRefresh(root);
            }
            if (_isClosed || _missingDocumentWarning is not null)
            {
                return;
            }

            var ok = new Button
            {
                Content = AppText.Get("UiClose"), IsDefault = true, IsCancel = true, MinWidth = 72,
                HorizontalAlignment = HorizontalAlignment.Right, HorizontalContentAlignment = HorizontalAlignment.Center
            };
            ok.Classes.Add("ReaderPrimaryButton");
            var message = new TextBlock
            {
                Text = AppText.Format("UiDocumentUnavailable", path),
                TextWrapping = Avalonia.Media.TextWrapping.Wrap
            };
            var dialog = new Window
            {
                Title = AppText.Get("UiMissingDocumentTitle"),
                Width = 430,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                FontFamily = FontFamily,
                FontSize = FontSize,
                Content = new StackPanel { Margin = new Thickness(20), Spacing = 15, Children = { message, ok } }
            };
            dialog.SetResourceReference(BackgroundProperty, "ReaderSurface");
            dialog.SetResourceReference(ForegroundProperty, "ReaderText");
            _missingDocumentWarning = dialog;
            ok.Click += (_, _) => dialog.Close();
            try
            {
                await dialog.ShowDialog(this);
            }
            finally
            {
                _missingDocumentWarning = null;
            }
        }
    }
}
