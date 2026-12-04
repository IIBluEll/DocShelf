using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace DocShelf.Core
{
    public static class MarkdownRenderer
    {
        private static readonly MarkdownPipeline PIPELINE = new MarkdownPipelineBuilder()
            .UsePipeTables()
            .UseTaskLists()
            .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
            .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
            .DisableHtml()
            .Build();

        public static string RenderHtml(string markdown)
        {
            RenderedMarkdown rendered = Render(markdown);
            if (rendered.Headings.Count == 0)
            {
                return rendered.BodyHtml;
            }

            var tocHtml = new StringBuilder("<nav class=\"document-toc\" aria-label=\"목차\"><strong>목차</strong><ul>");
            foreach (TocItem heading in rendered.Headings)
            {
                tocHtml.AppendLine($"<li class=\"toc-level-{heading.Level}\"><a href=\"#{Uri.EscapeDataString(heading.Anchor)}\">{WebUtility.HtmlEncode(heading.Title)}</a></li>");
            }

            return tocHtml.Append("</ul></nav>\n").Append(rendered.BodyHtml).ToString();
        }

        public static RenderedMarkdown Render(string markdown, Func<string, bool, string?>? resolveLink = null)
        {
            MarkdownDocument document = Markdown.Parse(markdown, PIPELINE);
            IReadOnlyList<TocItem> headings = GetHeadings(document);
            if (resolveLink is not null)
            {
                foreach (LinkInline link in document.Descendants<LinkInline>())
                {
                    string? url = link.GetDynamicUrl?.Invoke() ?? link.Url;
                    link.GetDynamicUrl = null;
                    link.Url = url is null ? string.Empty : resolveLink(url, link.IsImage) ?? string.Empty;
                }

                foreach (AutolinkInline autolink in document.Descendants<AutolinkInline>().ToArray())
                {
                    string? url = autolink.IsEmail ? null : resolveLink(autolink.Url, false);
                    var label = new LiteralInline(autolink.Url);
                    if (url is null)
                    {
                        autolink.ReplaceBy(label);
                    }
                    else
                    {
                        var link = new LinkInline { Url = url };
                        link.AppendChild(label);
                        autolink.ReplaceBy(link);
                    }
                }
            }

            return new RenderedMarkdown(document.ToHtml(PIPELINE), headings);
        }

        internal static IReadOnlyList<TocItem> ParseHeadings(string markdown)
        {
            return GetHeadings(Markdown.Parse(markdown, PIPELINE));
        }

        private static IReadOnlyList<TocItem> GetHeadings(MarkdownDocument document)
        {
            var headings = new List<TocItem>();
            var usedIds = new HashSet<string>(StringComparer.Ordinal);
            using var titleWriter = new StringWriter();
            var titleRenderer = new HtmlRenderer(titleWriter) { EnableHtmlForInline = false };

            foreach (HeadingBlock heading in document.Descendants<HeadingBlock>())
            {
                HtmlAttributes? attributes = heading.TryGetAttributes();
                if (attributes is null || attributes.Id is not { Length: > 0 } id || heading.Inline is null)
                {
                    continue;
                }

                string baseId = id;
                for (int suffix = 1; !usedIds.Add(id); suffix++)
                {
                    id = $"{baseId}-{suffix}";
                }
                attributes.Id = id;

                titleWriter.GetStringBuilder().Clear();
                titleRenderer.Render(heading.Inline);
                string title = WebUtility.HtmlDecode(titleWriter.ToString()).Trim();
                headings.Add(new TocItem(id, title.Length == 0 ? id : title, heading.Level)
                {
                    SourceOffset = heading.Span.Start
                });
            }

            return headings.AsReadOnly();
        }
    }

    public sealed record TocItem(string Anchor, string Title, int Level)
    {
        public int Indent => (Level - 1) * 12;
        public int SourceOffset { get; init; }
    }

    public sealed record RenderedMarkdown(string BodyHtml, IReadOnlyList<TocItem> Headings);
}
