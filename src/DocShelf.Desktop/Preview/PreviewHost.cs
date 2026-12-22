using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;

namespace DocShelf.Desktop
{
    internal sealed class PreviewHost : IDisposable
    {
        private readonly NativeWebView BROWSER;
        private static readonly Uri BLANK_URI = new("about:blank");
        private DirectoryInfo? _previewFolder;
        private Uri? _address;
        private PreviewPage? _page;
        private PendingExport? _pendingExport;
        private bool _disposed;

        public event Action<string>? ShortcutPressed;
        public event Action<PreviewPage>? Ready;
        public event Action<PreviewPage>? Failed;
        public event Action<PreviewPage, ReadingPosition, double>? PositionChanged;
        public event Action<PreviewPage, PreviewLink>? LinkActivated;
        public event Action<PreviewPage, string>? CodeCopyRequested;

        public PreviewHost(NativeWebView browser, DocumentAppearance appearance)
        {
            BROWSER = browser;
            ApplyBackground(appearance);
            BROWSER.EnvironmentRequested += (_, args) =>
            {
                args.EnableDevTools = false;
                if (args is AppleWKWebViewEnvironmentRequestedEventArgs apple)
                {
                    apple.NonPersistentDataStore = true;
                }
                else if (args is WindowsWebView2EnvironmentRequestedEventArgs windows)
                {
                    windows.UserDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "DocShelf", "WebView2");
                }
            };
            BROWSER.NavigationStarted += OnNavigatingActioned;
            BROWSER.NavigationCompleted += OnNavigationCompletedActioned;
            BROWSER.NewWindowRequested += (_, args) => args.Handled = true;
            BROWSER.WebMessageReceived += OnMessageReceivedActioned;
            BROWSER.ProcessTerminated += (_, _) =>
            {
                _pendingExport?.Completion.TrySetException(new InvalidOperationException(AppText.Get("UiPreviewClosedDuringExport")));
                if (_page is { } page)
                {
                    Failed?.Invoke(page);
                }
            };
        }

        private sealed record ExportRenderResult(string? Html, int FailedDiagrams, int MissingImages);
        private sealed record PendingExport(string Id, bool Print, TaskCompletionSource<ExportRenderResult> Completion);
        private sealed record PrintLayout(DocumentAppearance Appearance, double ContentHeight, string PageStyle);

        public async Task Show_async(PreviewPage page, CancellationToken token)
        {
            _pendingExport?.Completion.TrySetCanceled();
            string html = await Task.Run(() => PreviewContent.Build(page, token), token);
            token.ThrowIfCancellationRequested();
            Uri address = BLANK_URI;
            if (OperatingSystem.IsWindows())
            {
                DirectoryInfo folder = _previewFolder ??= Directory.CreateTempSubdirectory("DocShelf-preview-");
                string path = Path.Combine(folder.FullName, page.Id + ".html");
                try
                {
                    await File.WriteAllTextAsync(path, html, token);
                    token.ThrowIfCancellationRequested();
                    address = new Uri(path);
                }
                catch
                {
                    DeletePreviewFile(path);
                    throw;
                }
            }

            Uri? previous = _address;
            _page = page;
            _address = address;
            ApplyBackground(page.Appearance);
            if (address.IsFile)
            {
                BROWSER.Navigate(address);
            }
            else
            {
                BROWSER.NavigateToString(html, BLANK_URI);
            }
            if (previous is { IsFile: true })
            {
                DeletePreviewFile(previous.LocalPath);
            }
        }

        public void InvalidateDocument()
        {
            _pendingExport?.Completion.TrySetCanceled();
            _page = null;
        }

        public void Clear()
        {
            InvalidateDocument();
            Uri? address = _address;
            _address = null;
            BROWSER.Navigate(BLANK_URI);
            if (address is { IsFile: true })
            {
                DeletePreviewFile(address.LocalPath);
            }
        }

        private static void DeletePreviewFile(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A previous navigation may still have the file open. Retry when closing.
            }
        }

        public async Task JumpToHeading_async(string anchor)
        {
            if (_page is not null)
            {
                string argument = JsonSerializer.Serialize(anchor);
                await BROWSER.InvokeScript($"window.DocShelfView?.jumpToHeading({argument})");
            }
        }

        public async Task JumpToSourceMatch_async(PreviewPage page, int line, int column, string term)
        {
            if (!_disposed && _page == page)
            {
                string location = JsonSerializer.Serialize(new { line, column, term });
                await BROWSER.InvokeScript($"window.DocShelfView?.jumpToSourceMatch({location})");
            }
        }

        public async Task<ReadingPosition?> GetReadingPosition_async()
        {
            if (_page is null)
            {
                return null;
            }

            try
            {
                string? result = await BROWSER.InvokeScript("JSON.stringify(window.DocShelfView?.getReadingPosition())");
                if (string.IsNullOrEmpty(result))
                {
                    return null;
                }

                if (result[0] == '"')
                {
                    result = JsonSerializer.Deserialize<string>(result);
                }
                return result is null ? null : JsonSerializer.Deserialize<ReadingPosition>(result);
            }
            catch (Exception exception) when (exception is InvalidOperationException or COMException or JsonException)
            {
                return null;
            }
        }

        public async Task OpenFindBar_async(string findTerm)
        {
            if (OperatingSystem.IsWindows() && BROWSER.TryGetPlatformHandle() is IWindowsWebView2PlatformHandle windows &&
                await WindowsWebViewFeatures.TryOpenFindBar_async(windows, findTerm))
            {
                return;
            }

            string argument = JsonSerializer.Serialize(findTerm);
            await BROWSER.InvokeScript($"window.DocShelfView?.openFind({argument})");
        }

        public async Task<bool> ContainsRenderedText_async(string findTerm)
        {
            string argument = JsonSerializer.Serialize(findTerm);
            string? result = await BROWSER.InvokeScript($"window.DocShelfView?.containsRenderedText({argument})");
            return result != "false";
        }

        public async Task ApplyAppearance_async(PreviewPage page, DocumentAppearance appearance)
        {
            if (!_disposed && _page == page)
            {
                ApplyBackground(appearance);
                string options = JsonSerializer.Serialize(appearance);
                await BROWSER.InvokeScript($"window.DocShelfView?.applyAppearance({options})");
            }
        }

        private void ApplyBackground(DocumentAppearance appearance)
        {
            Color color = Color.Parse(appearance.GetBackgroundColor());
            if (BROWSER.Background is not ISolidColorBrush brush || brush.Color != color)
            {
                BROWSER.Background = new SolidColorBrush(color);
            }
        }

        public async Task<HtmlExportBody> PrepareHtmlExport_async(PreviewPage page, bool keepCodeHighlight, CancellationToken token)
        {
            string id = Guid.NewGuid().ToString("N");
            ExportRenderResult result = await PrepareExport_async(id, page, keepCodeHighlight, null, token);
            return new HtmlExportBody(id, result.Html!, result.FailedDiagrams);
        }

        public bool SupportsPdfPageNumbers() => OperatingSystem.IsWindows();

        public async Task<(int MissingImages, int FailedDiagrams)> PrintPdf_async(PreviewPage page, PdfExportOptions options,
            DocumentAppearance appearance, string outputPath, bool keepCodeHighlight, CancellationToken token)
        {
            EnsureExportPage(page, token);
            string paper = options.Letter ? "letter" : "A4";
            string orientation = options.Landscape ? "landscape" : "portrait";
            string numbers = options.PageNumbers
                ? "@bottom-center { content: counter(page) ' / ' counter(pages); color: #4c607b; font: 9pt 'Segoe UI', sans-serif; }"
                : string.Empty;
            string pageStyle = FormattableString.Invariant(
                $"@page {{ size: {paper} {orientation}; margin: {options.MarginTop}mm {options.MarginRight}mm {options.MarginBottom}mm {options.MarginLeft}mm; {numbers} }}");
            var layout = new PrintLayout(appearance, options.ContentHeight, pageStyle);
            string id = Guid.NewGuid().ToString("N");
            try
            {
                ExportRenderResult result = await PrepareExport_async(id, page, keepCodeHighlight, layout, token);
                EnsureExportPage(page, token);
                var platformHandle = BROWSER.TryGetPlatformHandle();
                if (OperatingSystem.IsWindows() && platformHandle is IWindowsWebView2PlatformHandle windows)
                {
                    await WindowsWebViewFeatures.PrintPdf_async(windows, options, outputPath);
                    EnsureExportPage(page, token);
                }
                else if (OperatingSystem.IsMacOS() && platformHandle is IAppleWKWebViewPlatformHandle apple)
                {
                    MacPdfPrinter.Save(apple, options, outputPath);
                }
                else
                {
                    using Stream pdf = await BROWSER.PrintToPdfStreamAsync();
                    EnsureExportPage(page, token);
                    if (!pdf.CanRead || pdf.CanSeek && pdf.Length == 0)
                    {
                        throw new IOException(AppText.Get("UiPdfGenerationFailed"));
                    }

                    using var output = File.Create(outputPath);
                    await pdf.CopyToAsync(output, token);
                }

                return (result.MissingImages, result.FailedDiagrams);
            }
            finally
            {
                if (!_disposed && _page == page)
                {
                    try
                    {
                        string argument = JsonSerializer.Serialize(id);
                        await BROWSER.InvokeScript($"window.DocShelfView?.endDocumentExport({argument})");
                    }
                    catch (Exception exception) when (exception is InvalidOperationException or COMException)
                    {
                        // The preview was replaced or stopped while closing the print layout.
                    }
                }
            }
        }

        private void EnsureExportPage(PreviewPage page, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_disposed || _page != page)
            {
                throw new OperationCanceledException();
            }
        }

        private async Task<ExportRenderResult> PrepareExport_async(string id, PreviewPage page, bool keepCodeHighlight,
            PrintLayout? printLayout, CancellationToken token)
        {
            EnsureExportPage(page, token);
            if (_pendingExport is not null)
            {
                throw new InvalidOperationException(AppText.Get("UiDocumentNotReadyToExport"));
            }

            var request = new PendingExport(id, printLayout is not null,
                new TaskCompletionSource<ExportRenderResult>(TaskCreationOptions.RunContinuationsAsynchronously));
            _pendingExport = request;
            try
            {
                string options = JsonSerializer.Serialize(new
                {
                    request.Id,
                    PagePrefix = page.Prefix,
                    Body = page.RenderedBody,
                    KeepCodeHighlight = keepCodeHighlight,
                    ExternalLinks = page.Links.Select(link => link.IsExternal ? link.Target : null).ToArray(),
                    PrintLayout = printLayout
                });
                string? started = await BROWSER.InvokeScript($"window.DocShelfView?.beginDocumentExport({options})");
                EnsureExportPage(page, token);
                if (started != "true")
                {
                    throw new InvalidOperationException(AppText.Get("UiStartExportFailed"));
                }

                return await request.Completion.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
            }
            catch (TimeoutException exception)
            {
                throw new InvalidOperationException(AppText.Get("UiCreateExportBodyFailed"), exception);
            }
            finally
            {
                _pendingExport = null;
            }
        }

        private void CompleteExport(JsonElement message)
        {
            if (_pendingExport is not { } request || !message.TryGetProperty("id", out JsonElement id)
                || id.ValueKind != JsonValueKind.String || id.GetString() != request.Id)
            {
                return;
            }

            string? markup = message.TryGetProperty("body", out JsonElement body) && body.ValueKind == JsonValueKind.String
                ? body.GetString() : null;
            if ((request.Print || !string.IsNullOrEmpty(markup))
                && message.TryGetProperty("failedDiagrams", out JsonElement failed) && failed.ValueKind == JsonValueKind.Number
                && failed.TryGetInt32(out int failedDiagrams) && message.TryGetProperty("missingImages", out JsonElement missing)
                && missing.ValueKind == JsonValueKind.Number && missing.TryGetInt32(out int missingImages))
            {
                request.Completion.TrySetResult(new ExportRenderResult(markup, failedDiagrams, missingImages));
                return;
            }

            string? error = message.TryGetProperty("error", out JsonElement detail) && detail.ValueKind == JsonValueKind.String
                ? detail.GetString() : null;
            request.Completion.TrySetException(new InvalidOperationException(error ?? AppText.Get("UiCreateExportBodyFailed")));
        }

        private void OnNavigatingActioned(object? sender, WebViewNavigationStartingEventArgs eventArgs)
        {
            eventArgs.Cancel = eventArgs.Request is { } uri && uri != (_address ?? BLANK_URI);
        }

        private void OnNavigationCompletedActioned(object? sender, WebViewNavigationCompletedEventArgs eventArgs)
        {
            if (!eventArgs.IsSuccess && _page is { } page && (_address == eventArgs.Request || eventArgs.Request is null))
            {
                Failed?.Invoke(page);
            }
        }

        private async Task LoadMermaid_async(PreviewPage page)
        {
            string source = "null";
            try
            {
                source = await Task.Run(PreviewContent.GetMermaidSourceArgument);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Let the reader and exporter report the unavailable diagram renderer.
            }

            if (_disposed || _page != page)
            {
                return;
            }

            try
            {
                await BROWSER.InvokeScript($"window.DocShelfView?.provideMermaid('{page.Id}', {source})");
            }
            catch (Exception exception) when (exception is InvalidOperationException or COMException or NotImplementedException)
            {
                // The WebView may have navigated away. The renderer stops waiting if the request expires.
            }
        }

        private void OnMessageReceivedActioned(object? sender, WebMessageReceivedEventArgs eventArgs)
        {
            PreviewPage? page = _page;
            if (page is null || eventArgs.Body is not { } body)
            {
                return;
            }

            try
            {
                using JsonDocument message = JsonDocument.Parse(body);
                JsonElement root = message.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("page", out JsonElement route)
                    || route.ValueKind != JsonValueKind.String || route.GetString() != page.Id
                    || !root.TryGetProperty("type", out JsonElement type)
                    || type.ValueKind != JsonValueKind.String)
                {
                    return;
                }

                switch (type.GetString())
                {
                    case "shortcut" when root.TryGetProperty("key", out JsonElement key) && key.ValueKind == JsonValueKind.String:
                        ShortcutPressed?.Invoke(key.GetString()!);
                        break;
                    case "ready":
                        Ready?.Invoke(page);
                        break;
                    case "load-mermaid":
                        _ = LoadMermaid_async(page);
                        break;
                    case "document-export":
                        CompleteExport(root);
                        break;
                    case "copy-code" when root.TryGetProperty("text", out JsonElement code) && code.ValueKind == JsonValueKind.String:
                        if (code.GetString() is { Length: > 0 } text)
                        {
                            CodeCopyRequested?.Invoke(page, text);
                        }
                        break;
                    case "position" when root.TryGetProperty("position", out JsonElement position):
                        if (position.Deserialize<ReadingPosition>() is { } readingPosition)
                        {
                            double pixelRatio = root.TryGetProperty("pixelRatio", out JsonElement ratio)
                                && ratio.ValueKind == JsonValueKind.Number && ratio.TryGetDouble(out double value) ? value : 0;
                            PositionChanged?.Invoke(page, readingPosition, pixelRatio);
                        }
                        break;
                    case "link" when root.TryGetProperty("index", out JsonElement linkIndex) && linkIndex.ValueKind == JsonValueKind.Number:
                        if (linkIndex.TryGetInt32(out int index) && index >= 0 && index < page.Links.Count)
                        {
                            LinkActivated?.Invoke(page, page.Links[index]);
                        }
                        break;
                }
            }
            catch (JsonException)
            {
                // Ignore invalid messages from the renderer.
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _pendingExport?.Completion.TrySetCanceled();
            BROWSER.NavigationStarted -= OnNavigatingActioned;
            BROWSER.NavigationCompleted -= OnNavigationCompletedActioned;
            BROWSER.WebMessageReceived -= OnMessageReceivedActioned;
            if (_previewFolder is { Exists: true } folder)
            {
                foreach (FileInfo file in folder.EnumerateFiles("*.html"))
                {
                    DeletePreviewFile(file.FullName);
                }
                try
                {
                    folder.Delete();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }
}
