using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DocShelf.Desktop
{
    internal sealed class PreviewHost : IDisposable
    {
        private const string PREVIEW_HEADERS = "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n"
            + "Content-Security-Policy: default-src 'none'; script-src https://docshelf.invalid/app/; "
            + "style-src 'self' 'unsafe-inline'; img-src 'self' blob:; base-uri 'none'; form-action 'none'";

        private static readonly IReadOnlyDictionary<string, (string Path, string Type)> APP_ASSETS =
            new Dictionary<string, (string, string)>(StringComparer.Ordinal)
            {
                ["/app/viewer.css"] = ("viewer.css", "text/css; charset=utf-8"),
                ["/app/viewer.js"] = ("viewer.js", "text/javascript; charset=utf-8"),
                ["/app/mermaid.min.js"] = ("vendor/mermaid.min.js", "text/javascript; charset=utf-8"),
                ["/app/highlight.min.js"] = ("vendor/highlight.min.js", "text/javascript; charset=utf-8"),
                ["/app/github.min.css"] = ("vendor/github.min.css", "text/css; charset=utf-8")
            };

        private readonly WebView2 BROWSER;
        private Task? _initialization;
        private PreviewPage? _page;
        private ulong _navigationId;
        private bool _disposed;

        public event Action<PreviewPage>? Ready;
        public event Action<PreviewPage>? Failed;
        public event Action<PreviewPage, ReadingPosition>? PositionChanged;
        public event Action<PreviewPage, PreviewLink>? LinkActivated;

        public PreviewHost(WebView2 browser)
        {
            BROWSER = browser;
        }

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
        }

        public void Show(PreviewPage page)
        {
            _page = page;
            BROWSER.CoreWebView2.Navigate(page.Address);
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

        private static bool TryGetIndex(string path, string prefix, int count, out int index)
        {
            index = -1;
            return path.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(path.AsSpan(prefix.Length), out index) && index >= 0 && index < count;
        }

        private void OnNavigatingActioned(object? sender, CoreWebView2NavigationStartingEventArgs eventArgs)
        {
            eventArgs.Cancel = _page is null || eventArgs.Uri != _page.Address;
            if (!eventArgs.Cancel)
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
            BROWSER.Dispose();
        }
    }
}
