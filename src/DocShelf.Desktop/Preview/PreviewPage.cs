using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using DocShelf.Core;

namespace DocShelf.Desktop
{
    internal sealed class PreviewPage
    {
        public const string ORIGIN = "https://docshelf.invalid";

        private readonly List<PreviewImage> IMAGES = new();
        private readonly List<PreviewLink> LINKS = new();

        public string Id { get; } = Guid.NewGuid().ToString("N");
        public string Prefix => $"/preview/{Id}/";
        public string Address => ORIGIN + Prefix;
        public string DocumentPath { get; }
        public string AllowedRoot { get; }
        public READING_MODE Mode { get; }
        public string EncodingName { get; }
        public bool IsPlainText { get; }
        public DocumentAppearance Appearance { get; }
        public IReadOnlyList<TocItem> Headings { get; }
        public IReadOnlyList<PreviewImage> Images => IMAGES;
        public IReadOnlyList<PreviewLink> Links => LINKS;
        public string RenderedBody { get; }
        public byte[] Html { get; }

        public PreviewPage(string text, string documentPath, string allowedRoot, ReadingPosition position, READING_MODE mode,
            DocumentAppearance appearance, string encodingName)
        {
            DocumentPath = documentPath;
            AllowedRoot = allowedRoot;
            Mode = mode;
            EncodingName = encodingName;
            Appearance = appearance;
            IsPlainText = LocalDocumentPaths.IsPlainText(documentPath);
            if (IsPlainText)
            {
                Headings = Array.Empty<TocItem>();
                RenderedBody = $"<div class=\"plain-text-document\">{WebUtility.HtmlEncode(text)}</div>";
            }
            else
            {
                RenderedMarkdown rendered = MarkdownRenderer.Render(text, RouteLink);
                Headings = rendered.Headings;
                RenderedBody = rendered.BodyHtml;
            }

            string modeName = mode.ToString().ToLowerInvariant();
            string sourceHtml = mode == READING_MODE.READING ? string.Empty : RenderSource(text, Headings);
            string sourceLabel = WebUtility.HtmlEncode(AppText.Get(IsPlainText ? "UiTextSource" : "UiMarkdownSource"));
            string bodyHtml = mode == READING_MODE.SOURCE ? string.Empty : RenderedBody;
            string serializedPosition = WebUtility.HtmlEncode(JsonSerializer.Serialize(position));
            string serializedAppearance = WebUtility.HtmlEncode(JsonSerializer.Serialize(appearance));
            string serializedUiText = WebUtility.HtmlEncode(JsonSerializer.Serialize(new
            {
                MermaidUnavailable = AppText.Get("UiWebMermaidUnavailable"),
                MermaidDiagram = AppText.Get("UiWebMermaidDiagram"),
                MermaidError = AppText.Get("UiWebMermaidError"),
                DiagramUnavailable = AppText.Get("UiWebDiagramUnavailable"),
                Code = AppText.Get("UiWebCode"),
                Copy = AppText.Get("UiWebCopy"),
                CopyCode = AppText.Get("UiWebCopyCode"),
                ImageUnavailable = AppText.Get("UiWebImageUnavailable"),
                ExportPreparationError = AppText.Get("UiWebExportPreparationError")
            }));
            Html = Encoding.UTF8.GetBytes($@"<!doctype html>
<html lang=""{AppText.LanguageCode}"">
<head>
  <meta charset=""utf-8"">
  <meta name=""viewport"" content=""width=device-width, initial-scale=1"">
  <title>DocShelf</title>
  <link rel=""stylesheet"" href=""/app/viewer.css"">
  <script defer src=""/app/mermaid.min.js""></script>
  <script defer src=""/app/highlight.min.js""></script>
  <script defer src=""/app/viewer.js""></script>
</head>
<body data-position=""{serializedPosition}"" data-mode=""{modeName}"" data-appearance=""{serializedAppearance}"" data-ui-text=""{serializedUiText}"">
  <div class=""document-layout"">
    <pre id=""source-pane"" tabindex=""0"" aria-label=""{sourceLabel}""><code>{sourceHtml}</code></pre>
    <main>{bodyHtml}</main>
  </div>
</body>
</html>");
        }

        private static string RenderSource(string text, IReadOnlyList<TocItem> headings)
        {
            var html = new StringBuilder(text.Length);
            int offset = 0;
            foreach (TocItem heading in headings)
            {
                int nextOffset = heading.SourceOffset;
                if (nextOffset < offset || nextOffset > text.Length)
                {
                    continue;
                }

                html.Append(WebUtility.HtmlEncode(text.Substring(offset, nextOffset - offset)));
                ReadOnlySpan<char> remainder = text.AsSpan(nextOffset);
                int lineBreak = remainder.IndexOfAny('\r', '\n');
                int length = lineBreak >= 0 ? lineBreak : remainder.Length;
                html.Append("<span data-source-anchor=\"").Append(WebUtility.HtmlEncode(heading.Anchor)).Append("\">");
                html.Append(WebUtility.HtmlEncode(text.Substring(nextOffset, length))).Append("</span>");
                offset = nextOffset + length;
            }

            html.Append(WebUtility.HtmlEncode(text.Substring(offset)));
            return html.ToString();
        }

        private string? RouteLink(string url, bool isImage)
        {
            if (url.Length == 0)
            {
                return null;
            }

            if (!isImage && Uri.TryCreate(url, UriKind.Absolute, out Uri? external)
                && (external.Scheme == Uri.UriSchemeHttps || external.Scheme == Uri.UriSchemeHttp))
            {
                return AddLink(new PreviewLink(external.AbsoluteUri, null, true));
            }

            int fragmentIndex = url.IndexOf('#');
            string pathPart = fragmentIndex < 0 ? url : url.Substring(0, fragmentIndex);
            string? anchor = fragmentIndex < 0 ? null : Uri.UnescapeDataString(url.Substring(fragmentIndex + 1));
            if (!isImage && pathPart.Length == 0)
            {
                return "#" + Uri.EscapeDataString(anchor ?? string.Empty);
            }

            string? localPath = LocalDocumentPaths.ResolveRelative(DocumentPath, AllowedRoot, pathPart);
            if (localPath is null)
            {
                return null;
            }

            if (!isImage)
            {
                return LocalDocumentPaths.IsSupportedDocument(localPath) ? AddLink(new PreviewLink(localPath, anchor, false)) : null;
            }

            string? contentType = Path.GetExtension(localPath).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                ".svg" => "image/svg+xml",
                ".bmp" => "image/bmp",
                ".ico" => "image/x-icon",
                ".avif" => "image/avif",
                _ => null
            };
            if (contentType is null)
            {
                return null;
            }

            string address = Prefix + "image/" + IMAGES.Count;
            IMAGES.Add(new PreviewImage(localPath, contentType));
            return address;
        }

        private string AddLink(PreviewLink link)
        {
            string address = Prefix + "link/" + LINKS.Count;
            LINKS.Add(link);
            return address;
        }
    }

    internal sealed record PreviewImage(string Path, string ContentType);
    internal sealed record PreviewLink(string Target, string? Anchor, bool IsExternal);
    internal sealed record ReadingPosition(string? Anchor = null, double Offset = 0, double ScrollY = 0, bool JumpToAnchor = false,
        string? SourceAnchor = null, double SourceOffset = 0, double SourceScrollY = 0, double SourceScrollX = 0, bool SourceIsActive = false);
}
