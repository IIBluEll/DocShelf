using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace DocShelf.Desktop
{
    internal static class PreviewContent
    {
        private static readonly Lazy<string> CSS = new(() => ReadAsset("viewer.css"));
        private static readonly Lazy<string> MERMAID_SOURCE_ARGUMENT = new(() => JsonSerializer.Serialize(ReadAsset("vendor/mermaid.min.js")));
        private static readonly Lazy<string[]> SCRIPTS = new(() => new[]
        {
            ReadAsset("vendor/highlight.min.js"),
            ReadAsset("viewer.js")
        });

        public static string GetMermaidSourceArgument() => MERMAID_SOURCE_ARGUMENT.Value;

        public static string Build(PreviewPage page, CancellationToken token)
        {
            string nonce = Guid.NewGuid().ToString("N");
            string policy = $"default-src 'none'; script-src 'nonce-{nonce}'; style-src 'unsafe-inline'; "
                + "img-src data: blob:; base-uri 'none'; form-action 'none'";
            string html = page.Html;
            int headEnd = html.IndexOf("</head>", StringComparison.Ordinal);
            int bodyEnd = html.LastIndexOf("</body>", StringComparison.Ordinal);
            var result = new StringBuilder();
            result.Append(html, 0, headEnd)
                .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"").Append(policy)
                .Append("\">\n<style>").Append(CSS.Value).Append("</style>\n")
                .Append("<style id=\"docshelf-preview-loading\">:root { background-color: ").Append(page.Appearance.GetBackgroundColor())
                .Append("; } body { visibility: hidden; }</style>\n")
                .Append(html, headEnd, bodyEnd - headEnd)
                .Append("<script id=\"docshelf-images\" type=\"application/json\">")
                .Append(JsonSerializer.Serialize(ReadImages(page, token))).Append("</script>\n");

            foreach (string script in SCRIPTS.Value)
            {
                result.Append("<script nonce=\"").Append(nonce).Append("\">\n").Append(script).Append("\n</script>\n");
            }
            return result.Append(html, bodyEnd, html.Length - bodyEnd).ToString();
        }

        private static string[] ReadImages(PreviewPage page, CancellationToken token)
        {
            string[] images = new string[page.Images.Count];
            for (int index = 0; index < images.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var image = page.Images[index];
                try
                {
                    using FileStream source = LocalDocumentPaths.OpenRead(image.Path, page.AllowedRoot);
                    using var buffer = new MemoryStream();
                    source.CopyTo(buffer);
                    images[index] = $"data:{image.ContentType};base64,{Convert.ToBase64String(buffer.GetBuffer(), 0, (int)buffer.Length)}";
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    images[index] = string.Empty;
                }
            }
            return images;
        }

        private static string ReadAsset(string relativePath) =>
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "WebAssets", relativePath));
    }
}
