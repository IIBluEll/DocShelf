using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DocShelf.Desktop
{
    internal sealed class PreviewHost : IDisposable
    {
        private const string PREVIEW_HEADERS = "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n"
            + "Content-Security-Policy: default-src 'none'; script-src https://docshelf.invalid/app/; "
            + "style-src 'self' 'unsafe-inline'; img-src 'self' blob: data:; base-uri 'none'; form-action 'none'";

        private static readonly IReadOnlyDictionary<string, (string Path, string Type)> APP_ASSETS =
            new Dictionary<string, (string, string)>(StringComparer.Ordinal)
            {
                ["/app/viewer.css"] = ("viewer.css", "text/css; charset=utf-8"),
                ["/app/viewer.js"] = ("viewer.js", "text/javascript; charset=utf-8"),
                ["/app/mermaid.min.js"] = ("vendor/mermaid.min.js", "text/javascript; charset=utf-8"),
                ["/app/highlight.min.js"] = ("vendor/highlight.min.js", "text/javascript; charset=utf-8")
            };

        private readonly WebView2 BROWSER;
        private Task? _initialization;
        private PreviewPage? _page;
        private PendingExport? _pendingExport;
        private ulong _navigationId;
        private bool _disposed;

        public event Action<PreviewPage>? Ready;
        public event Action<PreviewPage>? Failed;
        public event Action<PreviewPage, ReadingPosition>? PositionChanged;
        public event Action<PreviewPage, PreviewLink>? LinkActivated;
        public event Action<PreviewPage, string>? CodeCopyRequested;

        public PreviewHost(WebView2 browser)
        {
            BROWSER = browser;
        }

        private sealed record ExportRenderResult(string? Html, int FailedDiagrams, int MissingImages);
        private sealed record PendingExport(string Id, bool Print, TaskCompletionSource<ExportRenderResult> Completion);
        private sealed record PrintLayout(DocumentAppearance Appearance, double ContentHeight, string PageStyle);

        public async Task EnsureReady_async()
        {
            try
            {
                await (_initialization ??= Initialize_async());
            }
            catch
            {
                _initialization = null;
                throw;
            }
        }

        private async Task Initialize_async()
        {
            string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocShelf", "WebView2");
            CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profile);
            if (_disposed)
            {
                return;
            }

            await BROWSER.EnsureCoreWebView2Async(environment);
            if (_disposed)
            {
                return;
            }

            CoreWebView2 preview = BROWSER.CoreWebView2;
            preview.Settings.AreHostObjectsAllowed = false;
            preview.Settings.AreDefaultContextMenusEnabled = false;
            preview.Settings.AreDevToolsEnabled = false;
            preview.Settings.IsBuiltInErrorPageEnabled = false;
            preview.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            preview.WebResourceRequested += OnResourceRequestedActioned;
            preview.NavigationStarting += OnNavigatingActioned;
            preview.FrameNavigationStarting += (_, eventArgs) => eventArgs.Cancel = true;
            preview.NewWindowRequested += (_, eventArgs) => eventArgs.Handled = true;
            preview.DownloadStarting += (_, eventArgs) => eventArgs.Cancel = true;
            preview.NavigationCompleted += OnNavigationCompletedActioned;
            preview.WebMessageReceived += OnMessageReceivedActioned;
            preview.ProcessFailed += (_, _) => _pendingExport?.Completion.TrySetException(
                new InvalidOperationException(AppText.Get("UiPreviewClosedDuringExport")));
        }

        public void Show(PreviewPage page)
        {
            _pendingExport?.Completion.TrySetCanceled();
            _navigationId = 0;
            _page = page;
            BROWSER.CoreWebView2.Navigate(page.Address);
        }

        public void Clear()
        {
            _pendingExport?.Completion.TrySetCanceled();
            _navigationId = 0;
            _page = null;
            if (_initialization?.IsCompletedSuccessfully != true)
            {
                return;
            }

            try
            {
                BROWSER.CoreWebView2?.Navigate("about:blank");
            }
            catch (Exception exception) when (exception is InvalidOperationException or COMException)
            {
            }
        }

        public async Task JumpToHeading_async(string anchor)
        {
            if (_page is not null)
            {
                string argument = JsonSerializer.Serialize(anchor);
                await BROWSER.CoreWebView2.ExecuteScriptAsync($"window.DocShelfView?.jumpToHeading({argument})");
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
                string result = await BROWSER.CoreWebView2.ExecuteScriptAsync("window.DocShelfView?.getReadingPosition()");
                return JsonSerializer.Deserialize<ReadingPosition>(result);
            }
            catch (Exception exception) when (exception is InvalidOperationException or COMException or JsonException)
            {
                return null;
            }
        }

        private async void OnResourceRequestedActioned(object? sender, CoreWebView2WebResourceRequestedEventArgs eventArgs)
        {
            var browser = (CoreWebView2)sender!;
            if (eventArgs.Request.Method != "GET" || !Uri.TryCreate(eventArgs.Request.Uri, UriKind.Absolute, out Uri? uri)
                || uri.GetLeftPart(UriPartial.Authority) != PreviewPage.ORIGIN || uri.Query.Length != 0)
            {
                eventArgs.Response = browser.Environment.CreateWebResourceResponse(null, 403, "Forbidden", PREVIEW_HEADERS);
                return;
            }

            PreviewPage? page = _page;
            if (page is not null && eventArgs.ResourceContext == CoreWebView2WebResourceContext.Document && uri.AbsolutePath == page.Prefix)
            {
                var content = new MemoryStream(page.Html, writable: false);
                eventArgs.Response = browser.Environment.CreateWebResourceResponse(content, 200, "OK", "Content-Type: text/html; charset=utf-8\r\n" + PREVIEW_HEADERS);
                return;
            }

            using CoreWebView2Deferral deferral = eventArgs.GetDeferral();
            FileStream? stream = null;
            try
            {
                if (eventArgs.ResourceContext == CoreWebView2WebResourceContext.Image && page is not null
                    && TryGetIndex(uri.AbsolutePath, page.Prefix + "image/", page.Images.Count, out int index))
                {
                    PreviewImage image = page.Images[index];
                    stream = await Task.Run(() => LocalDocumentPaths.OpenRead(image.Path, page.AllowedRoot));
                    if (!_disposed && page == _page)
                    {
                        eventArgs.Response = browser.Environment.CreateWebResourceResponse(stream, 200, "OK", $"Content-Type: {image.ContentType}\r\n" + PREVIEW_HEADERS);
                        stream = null;
                        return;
                    }
                }
                else if ((eventArgs.ResourceContext is CoreWebView2WebResourceContext.Script or CoreWebView2WebResourceContext.Stylesheet)
                    && APP_ASSETS.TryGetValue(uri.AbsolutePath, out var asset))
                {
                    string path = Path.Combine(AppContext.BaseDirectory, "WebAssets", asset.Path);
                    stream = LocalDocumentPaths.OpenRead(path, null);
                    eventArgs.Response = browser.Environment.CreateWebResourceResponse(stream, 200, "OK", $"Content-Type: {asset.Type}\r\nX-Content-Type-Options: nosniff");
                    stream = null;
                    return;
                }

                if (!_disposed)
                {
                    eventArgs.Response = browser.Environment.CreateWebResourceResponse(null, 404, "Not Found", PREVIEW_HEADERS);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or COMException)
            {
                if (!_disposed)
                {
                    eventArgs.Response = browser.Environment.CreateWebResourceResponse(null, 404, "Not Found", PREVIEW_HEADERS);
                }
            }
            finally
            {
                stream?.Dispose();
            }
        }

        public async Task OpenFindBar_async(string findTerm)
        {
            CoreWebView2 preview = BROWSER.CoreWebView2;
            CoreWebView2FindOptions options = preview.Environment.CreateFindOptions();
            options.FindTerm = findTerm;

            await preview.Find.StartAsync(options);
        }

        public async Task<bool> ContainsRenderedText_async(string findTerm)
        {
            string argument = JsonSerializer.Serialize(findTerm);
            string result = await BROWSER.CoreWebView2.ExecuteScriptAsync($"window.DocShelfView?.containsRenderedText({argument})");
            return result != "false";
        }

        public async Task ApplyAppearance_async(PreviewPage page, DocumentAppearance appearance)
        {
            if (!_disposed && _page == page)
            {
                string options = JsonSerializer.Serialize(appearance);
                await BROWSER.CoreWebView2.ExecuteScriptAsync($"window.DocShelfView?.applyAppearance({options})");
            }
        }

        public async Task<HtmlExportBody> PrepareHtmlExport_async(PreviewPage page, bool keepCodeHighlight, CancellationToken token)
        {
            string id = Guid.NewGuid().ToString("N");
            ExportRenderResult result = await PrepareExport_async(id, page, keepCodeHighlight, null, token);
            return new HtmlExportBody(id, result.Html!, result.FailedDiagrams);
        }

        public bool SupportsPdfPageNumbers()
        {
            string version = BROWSER.CoreWebView2.Environment.BrowserVersionString;
            return CoreWebView2Environment.CompareBrowserVersions(version, "131.0.0.0") >= 0;
        }

        public async Task<(int MissingImages, int FailedDiagrams)> PrintPdf_async(PreviewPage page, PdfExportOptions options,
            DocumentAppearance appearance, string outputPath, bool keepCodeHighlight, CancellationToken token)
        {
            EnsureExportPage(page, token);
            const double MILLIMETERS_PER_INCH = 25.4;
            CoreWebView2 preview = BROWSER.CoreWebView2;
            CoreWebView2PrintSettings settings = preview.Environment.CreatePrintSettings();
            settings.MediaSize = CoreWebView2PrintMediaSize.Custom;
            settings.PageWidth = options.PaperWidth / MILLIMETERS_PER_INCH;
            settings.PageHeight = options.PaperHeight / MILLIMETERS_PER_INCH;
            settings.Orientation = options.Landscape ? CoreWebView2PrintOrientation.Landscape : CoreWebView2PrintOrientation.Portrait;
            settings.MarginTop = options.MarginTop / MILLIMETERS_PER_INCH;
            settings.MarginRight = options.MarginRight / MILLIMETERS_PER_INCH;
            settings.MarginBottom = options.MarginBottom / MILLIMETERS_PER_INCH;
            settings.MarginLeft = options.MarginLeft / MILLIMETERS_PER_INCH;
            settings.ShouldPrintBackgrounds = true;
            settings.ShouldPrintHeaderAndFooter = false;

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
                bool printed = await preview.PrintToPdfAsync(outputPath, settings);
                EnsureExportPage(page, token);
                if (!printed)
                {
                    throw new IOException(AppText.Get("UiPdfGenerationFailed"));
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
                        await preview.ExecuteScriptAsync($"window.DocShelfView?.endDocumentExport({argument})");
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
                string started = await BROWSER.CoreWebView2.ExecuteScriptAsync($"window.DocShelfView?.beginDocumentExport({options})");
                EnsureExportPage(page, token);
                if (started != "true")
                {
                    throw new InvalidOperationException(AppText.Get("UiStartExportFailed"));
                }

                return await request.Completion.Task.WaitAsync(token);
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

        private static bool TryGetIndex(string path, string prefix, int count, out int index)
        {
            index = -1;
            return path.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(path.AsSpan(prefix.Length), out index) && index >= 0 && index < count;
        }

        private void OnNavigatingActioned(object? sender, CoreWebView2NavigationStartingEventArgs eventArgs)
        {
            eventArgs.Cancel = eventArgs.Uri != (_page?.Address ?? "about:blank");
            if (!eventArgs.Cancel && _page is not null)
            {
                _navigationId = eventArgs.NavigationId;
            }
        }

        private void OnNavigationCompletedActioned(object? sender, CoreWebView2NavigationCompletedEventArgs eventArgs)
        {
            if (!eventArgs.IsSuccess && eventArgs.NavigationId == _navigationId && _page is not null)
            {
                Failed?.Invoke(_page);
            }
        }

        private void OnMessageReceivedActioned(object? sender, CoreWebView2WebMessageReceivedEventArgs eventArgs)
        {
            PreviewPage? page = _page;
            if (page is null || eventArgs.Source != page.Address)
            {
                return;
            }

            try
            {
                using JsonDocument message = JsonDocument.Parse(eventArgs.WebMessageAsJson);
                JsonElement root = message.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out JsonElement type)
                    || type.ValueKind != JsonValueKind.String)
                {
                    return;
                }

                switch (type.GetString())
                {
                    case "ready":
                        Ready?.Invoke(page);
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
                            PositionChanged?.Invoke(page, readingPosition);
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
            BROWSER.Dispose();
        }
    }
}
