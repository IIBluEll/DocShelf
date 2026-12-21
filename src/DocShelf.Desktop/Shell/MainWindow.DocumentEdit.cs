using Avalonia.Interactivity;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private readonly Dictionary<string, (string Root, string Hash)> LOCAL_DOCUMENT_SAVES = new(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        private bool _isDocumentEditorOpen;

        private void UpdateDocumentEditControls()
        {
            bool showEdit = !IsSettingsOrSupportOpen && !IsDocumentReviewOpen && _activeDocumentTab is { } tab
                && !LocalDocumentPaths.IsPlainText(tab.Path) && !IsQuickStartDocument(tab.Path);
            _editDocumentBtn.IsVisible = showEdit;
            _editDocumentBtn.IsEnabled = showEdit && !_isDocumentEditorOpen && _readyPage?.DocumentPath == _activeDocumentTab?.Path;
        }

        private async void OnEditDocumentActioned(object? sender, RoutedEventArgs eventArgs)
        {
            if (_isDocumentEditorOpen || IsSettingsOrSupportOpen || IsDocumentReviewOpen || _activeDocumentTab is not { } tab
                || _readyPage is not { IsPlainText: false } page || page.DocumentPath != tab.Path || IsQuickStartDocument(tab.Path))
            {
                return;
            }

            string path = tab.Path;
            string root = tab.ReadBoundary ?? Path.GetDirectoryName(path)!;
            _isDocumentEditorOpen = true;
            UpdateDocumentEditControls();

            try
            {
                MarkdownEditFile file = await MarkdownEditFile.Load_async(path, root);
                if (_isClosed || _activeDocumentTab != tab || IsSettingsOrSupportOpen || IsDocumentReviewOpen)
                {
                    return;
                }

                var editor = new MarkdownEditWindow(path, root, file)
                {
                    Width = Math.Clamp(Bounds.Width, 500, 880),
                    Height = Math.Clamp(Bounds.Height, 330, 620)
                };
                string? savedHash = await editor.ShowDialog<string?>(this);
                if (_isClosed)
                {
                    return;
                }

                if (savedHash is not null)
                {
                    LOCAL_DOCUMENT_SAVES[path] = (root, savedHash);
                    if (_pinnedDocumentTab == tab)
                    {
                        _pinnedDocumentDirty = true;
                    }
                    await CheckDocumentHistory_async(tab, recovered: false, savedText: editor.SavedText);
                }
                if ((savedHash is not null || editor.OriginalChanged) && _activeDocumentTab == tab && !IsSettingsOrSupportOpen)
                {
                    await RefreshDocument_async();
                }
            }
            catch (DecoderFallbackException)
            {
                if (!_isClosed && _activeDocumentTab == tab)
                {
                    SetDocumentStatus(AppText.Get("UiEditUnsupportedEncoding"));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                if (!_isClosed && _activeDocumentTab == tab)
                {
                    SetDocumentStatus(AppText.Format("UiEditOpenError", exception.Message));
                }
            }
            finally
            {
                _isDocumentEditorOpen = false;
                if (!_isClosed)
                {
                    UpdateDocumentEditControls();
                }
            }
        }
    }
}
