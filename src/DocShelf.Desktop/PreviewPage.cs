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
        public IReadOnlyList<TocItem> Headings { get; }
        public IReadOnlyList<PreviewImage> Images => IMAGES;
        public IReadOnlyList<PreviewLink> Links => LINKS;
        public byte[] Html { get; }

        public PreviewPage(string markdown, string documentPath, string allowedRoot, ReadingPosition position)
        {
            DocumentPath = documentPath;
            AllowedRoot = allowedRoot;
            RenderedMarkdown rendered = MarkdownRenderer.Render(markdown, RouteLink);
            Headings = rendered.Headings;
            string serializedPosition = WebUtility.HtmlEncode(JsonSerializer.Serialize(position));
            Html = Encoding.UTF8.GetBytes($@"<!doctype html>
<html lang=""ko"">
<head>
  <meta charset=""utf-8"">
  <meta name=""viewport"" content=""width=device-width, initial-scale=1"">
  <title>DocShelf</title>
  <link rel=""stylesheet"" href=""/app/viewer.css"">
  <link rel=""stylesheet"" href=""/app/github.min.css"">
  <script defer src=""/app/mermaid.min.js""></script>
  <script defer src=""/app/highlight.min.js""></script>
  <script defer src=""/app/viewer.js""></script>
</head>
<body data-position=""{serializedPosition}""><main>{rendered.BodyHtml}</main></body>
</html>");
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
                return LocalDocumentPaths.IsMarkdown(localPath) ? AddLink(new PreviewLink(localPath, anchor, false)) : null;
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
    internal sealed record ReadingPosition(string? Anchor = null, double Offset = 0, double ScrollY = 0, bool JumpToAnchor = false);
}
