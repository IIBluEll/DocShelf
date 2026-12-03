using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private CancellationTokenSource? _documentExportCancellation;

        private void UpdateExportControls()
        {
            bool enabled = _readyPage is not null && _documentExportCancellation is null;
            _exportHtmlMenuItem.IsEnabled = enabled;
            _exportHtmlBtn.IsEnabled = enabled;
            _exportPdfMenuItem.IsEnabled = enabled;
            _exportPdfBtn.IsEnabled = enabled;
        }

        private async void OnExportHtmlWithContentsActioned(object sender, RoutedEventArgs eventArgs)
        {
            await ExportHtml_async(includeContents: true);
        }

        private async void OnExportHtmlBodyActioned(object sender, RoutedEventArgs eventArgs)
        {
            await ExportHtml_async(includeContents: false);
        }

        private async Task ExportHtml_async(bool includeContents)
        {
            if (_isClosed || _documentExportCancellation is not null || _readyPage is not { } page || _activeDocumentTab is not { } tab)
            {
                return;
            }

            var picker = new SaveFileDialog
            {
                Title = "HTML 내보내기",
                Filter = "HTML 문서 (*.html;*.htm)|*.html;*.htm",
                DefaultExt = ".html",
                AddExtension = true,
                OverwritePrompt = true,
                CheckPathExists = true,
                FileName = Path.GetFileNameWithoutExtension(page.DocumentPath) + ".html"
            };
            if (picker.ShowDialog(this) != true || _isClosed)
            {
                return;
            }
            if (_readyPage != page)
            {
                _documentStatusTxt.Text = "문서가 갱신되었습니다. HTML 내보내기를 다시 실행하세요.";
                return;
            }

            string destination = picker.FileName;
            if (!Path.GetExtension(destination).Equals(".html", StringComparison.OrdinalIgnoreCase)
                && !Path.GetExtension(destination).Equals(".htm", StringComparison.OrdinalIgnoreCase))
            {
                _documentStatusTxt.Text = "파일 확장자를 .html 또는 .htm으로 지정하세요.";
                return;
            }

            string currentRoot = GetPreviewRoot(tab);
            string allowedRoot = LocalDocumentPaths.IsWithin(page.AllowedRoot, currentRoot) ? currentRoot : page.AllowedRoot;
            DocumentAppearance appearance = GetDocumentAppearance();
            bool overwrite = File.Exists(destination);
            using var export = new CancellationTokenSource();
            _documentExportCancellation = export;
            UpdateExportControls();
            _documentStatusTxt.Text = "HTML을 만드는 중…";

            try
            {
                HtmlExportBody body = await PREVIEW.PrepareHtmlExport_async(page, includeContents, export.Token);
                int missingImages = await HtmlDocumentExporter.Save_async(destination, page, allowedRoot, appearance, body, overwrite, export.Token);
                if (!_isClosed)
                {
                    string notices = GetExportNotices(missingImages, body.FailedDiagrams);
                    _documentStatusTxt.Text = $"HTML을 저장했습니다. {destination}{notices}";
                }
            }
            catch (OperationCanceledException)
            {
                if (!_isClosed)
                {
                    _documentStatusTxt.Text = "문서가 전환되거나 갱신되어 HTML 내보내기를 중단했습니다.";
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or COMException)
            {
                if (!_isClosed)
                {
                    _documentStatusTxt.Text = $"HTML을 내보낼 수 없습니다. {exception.Message}";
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

        private async void OnExportPdfActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_isClosed || _documentExportCancellation is not null || _readyPage is not { } page || _activeDocumentTab is not { } tab)
            {
                return;
            }

            using var export = new CancellationTokenSource();
            _documentExportCancellation = export;
            UpdateExportControls();
            string? temporaryPath = null;
            try
            {
                var dialog = new PdfExportWindow(_appearanceSettings.Style, PREVIEW.SupportsPdfPageNumbers()) { Owner = this };
                if (dialog.ShowDialog() != true || dialog.Options is not { } options || _isClosed)
                {
                    return;
                }
                EnsurePdfExportPage(page, tab, export.Token);

                var picker = new SaveFileDialog
                {
                    Title = "PDF 저장",
                    Filter = "PDF 문서 (*.pdf)|*.pdf",
                    DefaultExt = ".pdf",
                    AddExtension = true,
                    OverwritePrompt = true,
                    CheckPathExists = true,
                    FileName = Path.GetFileNameWithoutExtension(page.DocumentPath) + ".pdf"
                };
                if (picker.ShowDialog(this) != true || _isClosed)
                {
                    return;
                }
                EnsurePdfExportPage(page, tab, export.Token);

                string destination = picker.FileName;
                if (!Path.GetExtension(destination).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    _documentStatusTxt.Text = "파일 확장자를 .pdf로 지정하세요.";
                    return;
                }

                bool overwrite = File.Exists(destination);
                temporaryPath = Path.Combine(Path.GetDirectoryName(destination)!, $".docshelf-{Guid.NewGuid():N}.pdf");
                DocumentAppearance appearance = DocumentAppearance.From(_appearanceSettings with { Style = options.Style }, dark: false);
                _documentStatusTxt.Text = "PDF를 만드는 중…";
                var (missingImages, failedDiagrams) = await PREVIEW.PrintPdf_async(page, options, appearance, temporaryPath, export.Token);
                EnsurePdfExportPage(page, tab, export.Token);
                File.Move(temporaryPath, destination, overwrite);
                temporaryPath = null;
                _documentStatusTxt.Text = $"PDF를 저장했습니다. {destination}{GetExportNotices(missingImages, failedDiagrams)}";
            }
            catch (OperationCanceledException)
            {
                if (!_isClosed)
                {
                    _documentStatusTxt.Text = "문서 또는 Workspace가 변경되어 PDF 내보내기를 중단했습니다. 문서를 새로고침한 뒤 다시 시도하세요.";
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
                or COMException or ArgumentException)
            {
                if (!_isClosed)
                {
                    _documentStatusTxt.Text = $"PDF를 내보낼 수 없습니다. {exception.Message}";
                }
            }
            finally
            {
                if (temporaryPath is not null)
                {
                    try
                    {
                        File.Delete(temporaryPath);
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        if (!_isClosed)
                        {
                            _documentStatusTxt.Text += $" 임시 파일을 삭제할 수 없습니다. {temporaryPath}";
                        }
                    }
                }
                _documentExportCancellation = null;
                if (!_isClosed)
                {
                    UpdateExportControls();
                }
            }
        }

        private void EnsurePdfExportPage(PreviewPage page, DocumentTab tab, CancellationToken token)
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
                notices.Add($"읽을 수 없는 이미지 {missingImages}개");
            }
            if (failedDiagrams > 0)
            {
                notices.Add($"렌더링 실패로 원본을 포함한 Mermaid {failedDiagrams}개");
            }
            return notices.Count > 0 ? $" ({string.Join(", ", notices)})" : string.Empty;
        }
    }
}
