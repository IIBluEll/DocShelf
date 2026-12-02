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

        private static IReadOnlyList<TocItem> GetHeadings(MarkdownDocument document)
        {
            var headings = new List<TocItem>();
            using var titleWriter = new StringWriter();
            var titleRenderer = new HtmlRenderer(titleWriter) { EnableHtmlForInline = false };

            foreach (HeadingBlock heading in document.Descendants<HeadingBlock>())
            {
                string? id = heading.TryGetAttributes()?.Id;
                if (string.IsNullOrEmpty(id) || heading.Inline is null)
                {
                    continue;
                }

                titleWriter.GetStringBuilder().Clear();
                titleRenderer.Render(heading.Inline);
                string title = WebUtility.HtmlDecode(titleWriter.ToString()).Trim();
                headings.Add(new TocItem(id, title.Length == 0 ? id : title, heading.Level));
            }

            return headings.AsReadOnly();
        }
    }

    public sealed record TocItem(string Anchor, string Title, int Level)
    {
        public int Indent => (Level - 1) * 12;
    }

    public sealed record RenderedMarkdown(string BodyHtml, IReadOnlyList<TocItem> Headings);
}
