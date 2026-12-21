using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private DocumentTab? _pinnedDocumentTab;
        private PreviewHost? _pinnedPreview;
        private PreviewPage? _pinnedPreviewPage;
        private CancellationTokenSource? _pinnedLoadCancellation;
        private ReadingPosition _pinnedReadingPosition = new();
        private bool _pinnedDocumentDirty;

        private async void OnPinDocumentRightActioned(object? sender, RoutedEventArgs eventArgs)
        {
            if (sender is not MenuItem { CommandParameter: DocumentTab tab } || !DOCUMENT_TABS.Contains(tab))
            {
                return;
            }
            if (IsDocumentMissing(tab.Path))
            {
                await ShowMissingDocument_async(tab.Path);
                return;
            }
            if (DOCUMENT_TABS.Count < 2)
            {
                SetDocumentStatus(AppText.Get("UiPinNeedsOtherTab"));
                return;
            }
            if (_pinnedDocumentTab != tab)
            {
                UnpinDocument();
                _pinnedDocumentTab = tab;
                _pinnedReadingPosition = tab.Position;
                _pinnedDocumentDirty = true;
                _pinnedDocumentNameTxt.Text = tab.Name;
                ToolTip.SetTip(_pinnedDocumentNameTxt, tab.Path);
            }

            if (_activeDocumentTab == tab || _activeDocumentTab is null)
            {
                DocumentTab leftTab = _previousDocumentTab is { } previous && previous != tab && DOCUMENT_TABS.Contains(previous)
                    ? previous : DOCUMENT_TABS.First(other => other != tab);
                await ActivateDocumentTab_async(leftTab);
            }
            else
            {
                UpdatePinnedReader();
            }
        }

        private void OnUnpinDocumentActioned(object? sender, RoutedEventArgs eventArgs)
        {
            UnpinDocument();
            UpdatePinnedReader();
        }

        private void UnpinDocument()
        {
            _pinnedLoadCancellation?.Cancel();
            _pinnedLoadCancellation = null;
            _pinnedDocumentTab = null;
            _pinnedPreviewPage = null;
            _pinnedDocumentDirty = false;
            _pinnedPreviewArea.Content = null;
            _pinnedPreview?.Dispose();
            _pinnedPreview = null;
            _pinnedReaderStatusTxt.IsVisible = false;
        }

        private void UpdatePinnedReader()
        {
            if (_pinnedDocumentTab is { } pinned && !DOCUMENT_TABS.Contains(pinned))
            {
                UnpinDocument();
            }

            bool visible = _pinnedDocumentTab is not null && _activeDocumentTab is not null && _pinnedDocumentTab != _activeDocumentTab
                && !IsSettingsOrSupportOpen && !IsDocumentReviewOpen;
            if (_pinnedReader.IsVisible != visible)
            {
                _documentReaders.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
                _documentReaders.ColumnDefinitions[2].Width = visible ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
                _pinnedReader.IsVisible = visible;
                _pinnedReaderSplitter.IsVisible = visible;
            }

            if (visible && _pinnedDocumentDirty && _pinnedLoadCancellation is null)
            {
                _ = LoadPinnedDocument_async();
            }
        }

        private async Task LoadPinnedDocument_async()
        {
            if (_isClosed || _pinnedDocumentTab is not { } tab)
            {
                return;
            }
            _pinnedDocumentDirty = true;
            if (!_pinnedReader.IsVisible)
            {
                return;
            }

            _pinnedLoadCancellation?.Cancel();
            using var request = new CancellationTokenSource();
            _pinnedLoadCancellation = request;
            CancellationToken token = request.Token;
            _pinnedDocumentDirty = false;

            try
            {
                if (_pinnedPreview is null)
                {
                    var webView = new NativeWebView();
                    _pinnedPreview = new PreviewHost(webView);
                    _pinnedPreview.PositionChanged += OnPinnedPositionChangedActioned;
                    _pinnedPreview.LinkActivated += OnPinnedLinkActivatedActioned;
                    _pinnedPreview.CodeCopyRequested += OnCopyCodeActioned;
                    _pinnedPreview.ShortcutPressed += OnPinnedShortcutActioned;
                    _pinnedPreview.Ready += OnPinnedPreviewReadyActioned;
                    _pinnedPreview.Failed += OnPinnedPreviewFailedActioned;
                    _pinnedPreviewArea.Content = webView;
                }

                PreviewHost preview = _pinnedPreview;
                string root = GetPreviewRoot(tab);
                var (text, encodingName) = await ReadDocumentText_async(tab.Path, root, token);
                ReadingPosition position = _pinnedReadingPosition;
                DocumentAppearance appearance = GetDocumentAppearance();
                PreviewPage page = await Task.Run(() => new PreviewPage(text, tab.Path, root, position, READING_MODE.READING, appearance, encodingName, null), token);
                token.ThrowIfCancellationRequested();
                _pinnedPreviewPage = page;
                _pinnedReaderStatusTxt.IsVisible = false;
                _pinnedPreviewArea.IsVisible = true;
                await preview.Show_async(page, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or COMException or NotImplementedException)
            {
                if (!token.IsCancellationRequested)
                {
                    ShowPinnedReaderError(exception.Message);
                }
            }
            finally
            {
                if (_pinnedLoadCancellation == request)
                {
                    _pinnedLoadCancellation = null;
                }
            }
        }

        private void OnPinnedPositionChangedActioned(PreviewPage page, ReadingPosition position, double pixelRatio)
        {
            if (page == _pinnedPreviewPage)
            {
                _pinnedReadingPosition = position;
            }
        }

        private async void OnPinnedPreviewReadyActioned(PreviewPage page)
        {
            if (page == _pinnedPreviewPage && page.Appearance != GetDocumentAppearance())
            {
                await ApplyPinnedPreviewAppearance_async();
            }
        }

        private void OnPinnedPreviewFailedActioned(PreviewPage page)
        {
            if (page == _pinnedPreviewPage)
            {
                ShowPinnedReaderError(string.Empty);
            }
        }

        private void ShowPinnedReaderError(string detail)
        {
            _pinnedReaderStatusTxt.Text = AppText.Format("UiPinnedPreviewError", detail).TrimEnd();
            _pinnedReaderStatusTxt.IsVisible = true;
            _pinnedPreviewArea.IsVisible = false;
        }

        private async Task ApplyPinnedPreviewAppearance_async()
        {
            if (_pinnedPreview is { } preview && _pinnedPreviewPage is { } page)
            {
                try
                {
                    await preview.ApplyAppearance_async(page, GetDocumentAppearance());
                }
                catch (Exception exception) when (exception is InvalidOperationException or COMException or NotImplementedException)
                {
                    if (!_isClosed && page == _pinnedPreviewPage)
                    {
                        SetDocumentStatus(AppText.Get("UiApplyDocumentStyleError"));
                    }
                }
            }
        }

        private async void OnPinnedLinkActivatedActioned(PreviewPage page, PreviewLink link)
        {
            if (_pinnedReader.IsVisible && page == _pinnedPreviewPage && _pinnedDocumentTab is { } tab && _pinnedPreview is { } preview)
            {
                await OpenPreviewLink_async(page, link, tab, preview);
            }
        }

        private async void OnPinnedShortcutActioned(string key)
        {
            if (_isClosed || !_pinnedReader.IsVisible || _pinnedPreview is not { } preview)
            {
                return;
            }
            if (key != "f")
            {
                OnPreviewShortcutActioned(key);
                return;
            }

            try
            {
                await preview.OpenFindBar_async(string.Empty);
            }
            catch (Exception exception) when (exception is InvalidOperationException or COMException or NotImplementedException)
            {
                if (!_isClosed && preview == _pinnedPreview)
                {
                    SetDocumentStatus(AppText.Get("UiOpenFindError"));
                }
            }
        }
    }
}
