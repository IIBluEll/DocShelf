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
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private CancellationTokenSource? _documentExportCancellation;

        private void UpdateExportControls()
        {
            bool enabled = !IsSettingsOrSupportOpen && _readyPage is not null && _documentExportCancellation is null;
            _exportBtn.IsEnabled = enabled;
            _exportMenuItem.IsEnabled = enabled;
        }

        private async void OnExportDocumentActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_isClosed || IsSettingsOrSupportOpen || _documentExportCancellation is not null
                || _readyPage is not { } page || _activeDocumentTab is not { } tab)
            {
                return;
            }

            using var export = new CancellationTokenSource();
            _documentExportCancellation = export;
            UpdateExportControls();
            string format = AppText.Get("UiDocument");
            try
            {
                var dialog = new DocumentExportWindow(
                    page.DocumentPath, _appearanceSettings.Style, PREVIEW.SupportsPdfPageNumbers(), _readerSettings.KeepExportCodeHighlight)
                {
                    RequestedThemeVariant = ActualThemeVariant
                };
                if (Screens.ScreenFromWindow(this) is { } screen)
                {
                    dialog.MaxHeight = screen.WorkingArea.Height / screen.Scaling;
                }
                if (!await dialog.ShowDialog<bool>(this) || dialog.Request is not { } request || _isClosed)
                {
                    return;
                }

                format = request.Pdf is null ? "HTML" : "PDF";
                EnsureDocumentExportPage(page, tab, export.Token);
                SetDocumentStatus(AppText.Format("UiCreatingExport", format));
                var (missingImages, failedDiagrams) = request.Pdf is { } pdf
                    ? await ExportPdf_async(page, tab, request, pdf, export.Token)
                    : await ExportHtml_async(page, tab, request, export.Token);
                if (!_isClosed)
                {
                    string notices = GetExportNotices(missingImages, failedDiagrams);
                    SetDocumentStatus(AppText.Format("UiSavedExport", format, request.Destination, notices));
                }
            }
            catch (OperationCanceledException)
            {
                if (!_isClosed)
                {
                    SetDocumentStatus(AppText.Get("UiExportCanceledByChange"));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
                or COMException or ArgumentException or NotSupportedException)
            {
                if (!_isClosed)
                {
                    SetDocumentStatus(AppText.Format("UiExportFailed", format, exception.Message));
                }
            }
            finally
            {
                _documentExportCancellation = null;
                if (!_isClosed)
                {
                    UpdateExportControls();
                }
            }
        }

        private async Task<(int MissingImages, int FailedDiagrams)> ExportHtml_async(
            PreviewPage page, DocumentTab tab, DocumentExportRequest request, CancellationToken token)
        {
            DocumentAppearance appearance = request.HtmlTheme == HTML_EXPORT_THEME.CURRENT_DOCUMENT
                ? GetDocumentAppearance()
                : DocumentAppearance.From(_appearanceSettings with { Style = DOCUMENT_STYLE.CLEAN }, request.HtmlTheme == HTML_EXPORT_THEME.DARK);
            HtmlExportBody body = await PREVIEW.PrepareHtmlExport_async(page, request.KeepCodeHighlight, token);
            EnsureDocumentExportPage(page, tab, token);
            int missingImages = await HtmlDocumentExporter.Save_async(
                request.Destination, page, page.AllowedRoot, appearance, body, request.Overwrite, token);
            return (missingImages, body.FailedDiagrams);
        }

        private async Task<(int MissingImages, int FailedDiagrams)> ExportPdf_async(
            PreviewPage page, DocumentTab tab, DocumentExportRequest request, PdfExportOptions options, CancellationToken token)
        {
            string folder = Path.GetDirectoryName(request.Destination)!;
            string temporaryPath = Path.Combine(folder, $".docshelf-{Guid.NewGuid():N}.pdf");
            try
            {
                DocumentAppearance appearance = DocumentAppearance.From(_appearanceSettings with { Style = options.Style }, dark: false);
                if (request.KeepCodeHighlight)
                {
                    appearance = appearance with { CodePalette = GetDocumentAppearance().CodePalette };
                }
                var result = await PREVIEW.PrintPdf_async(page, options, appearance, temporaryPath, request.KeepCodeHighlight, token);
                EnsureDocumentExportPage(page, tab, token);
                File.Move(temporaryPath, request.Destination, request.Overwrite);
                return result;
            }
            finally
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Trace.TraceWarning(AppText.Get("UiDeleteTemporaryPdfLog"), exception.Message);
                }
            }
        }

        private void EnsureDocumentExportPage(PreviewPage page, DocumentTab tab, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_isClosed || _readyPage != page || _activeDocumentTab != tab || !LocalDocumentPaths.IsWithin(GetPreviewRoot(tab), page.AllowedRoot))
            {
                throw new OperationCanceledException();
            }
        }

        private static string GetExportNotices(int missingImages, int failedDiagrams)
        {
            var notices = new List<string>(2);
            if (missingImages > 0)
            {
                notices.Add(AppText.Format("UiExportMissingImages", missingImages));
            }
            if (failedDiagrams > 0)
            {
                notices.Add(AppText.Format("UiExportFailedDiagrams", failedDiagrams));
            }
            return notices.Count > 0 ? $" ({string.Join(", ", notices)})" : string.Empty;
        }
    }
}
