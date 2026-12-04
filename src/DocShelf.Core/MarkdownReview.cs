using System;
using System.Collections.Generic;
using System.Linq;

namespace DocShelf.Core
{
    public enum REVIEW_CHANGE_KIND
    {
        ADDED,
        MODIFIED,
        DELETED
    }

    public sealed record MarkdownSectionChange(string? Title, string? PreviousText, string? CurrentText, bool IsWholeDocument = false)
    {
        public REVIEW_CHANGE_KIND Kind => PreviousText is null ? REVIEW_CHANGE_KIND.ADDED
            : CurrentText is null ? REVIEW_CHANGE_KIND.DELETED : REVIEW_CHANGE_KIND.MODIFIED;
    }

    public static class MarkdownReview
    {
        private sealed record Section(string Key, string? Title, string Text);

        public static IReadOnlyList<MarkdownSectionChange> Compare(string previousText, string currentText, IReadOnlyList<TocItem> currentHeadings)
        {
            if (string.Equals(previousText, currentText, StringComparison.Ordinal))
            {
                return Array.Empty<MarkdownSectionChange>();
            }

            List<Section> previous = SplitSections(previousText, MarkdownRenderer.ParseHeadings(previousText));
            List<Section> current = SplitSections(currentText, currentHeadings);
            var previousByKey = previous.ToDictionary(section => section.Key, StringComparer.Ordinal);
            var currentKeys = current.Select(section => section.Key).ToHashSet(StringComparer.Ordinal);

            // Section identity alone cannot show that an entire section moved.
            if (!previous.Where(section => currentKeys.Contains(section.Key)).Select(section => section.Key)
                .SequenceEqual(current.Where(section => previousByKey.ContainsKey(section.Key)).Select(section => section.Key), StringComparer.Ordinal))
            {
                return new[] { new MarkdownSectionChange(null, NormalizeLineEndings(previousText), NormalizeLineEndings(currentText), IsWholeDocument: true) };
            }

            var changes = new List<MarkdownSectionChange>();
            foreach (Section section in current)
            {
                if (!previousByKey.TryGetValue(section.Key, out Section? previousSection) || previousSection.Text != section.Text)
                {
                    changes.Add(new MarkdownSectionChange(section.Title, previousSection?.Text, section.Text));
                }
            }

            foreach (Section section in previous)
            {
                if (!currentKeys.Contains(section.Key))
                {
                    changes.Add(new MarkdownSectionChange(section.Title, section.Text, null));
                }
            }

            return changes;
        }

        private static List<Section> SplitSections(string text, IReadOnlyList<TocItem> headings)
        {
            var sections = new List<Section>();
            var parents = new Stack<(int Level, string Key, string Title)>();
            var occurrences = new Dictionary<(string Parent, string Title), int>();
            string key = string.Empty;
            string? title = null;
            int start = 0;

            foreach (TocItem heading in headings.OrderBy(heading => heading.SourceOffset))
            {
                int end = heading.SourceOffset;
                if (end < start || end >= text.Length)
                {
                    continue;
                }
                if (title is not null || end > start)
                {
                    AddSection(sections, key, title, text[start..end]);
                }

                while (parents.TryPeek(out var parent) && parent.Level >= heading.Level)
                {
                    parents.Pop();
                }
                bool hasParent = parents.TryPeek(out var ancestor);
                var identity = (hasParent ? ancestor.Key : string.Empty, heading.Title);
                int occurrence = occurrences.GetValueOrDefault(identity) + 1;
                occurrences[identity] = occurrence;
                key = $"{identity.Item1}/{heading.Title.Length}:{heading.Title}:{occurrence}";
                string label = occurrence == 1 ? heading.Title : $"{heading.Title} ({occurrence})";
                title = hasParent ? $"{ancestor.Title} › {label}" : label;
                parents.Push((heading.Level, key, title));
                start = end;
            }

            if (title is not null || headings.Count == 0 || start < text.Length)
            {
                AddSection(sections, key, title, text[start..]);
            }

            return sections;
        }

        private static void AddSection(List<Section> sections, string key, string? title, string text)
        {
            string content = NormalizeLineEndings(text).TrimEnd('\n');
            if (title is not null || content.Length > 0)
            {
                sections.Add(new Section(key, title, content));
            }
        }

        private static string NormalizeLineEndings(string text)
        {
            return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        }
    }
}
