using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DocShelf.Desktop
{
    internal sealed record SectionReference(string Anchor, string Title);

    internal sealed record DocumentLibraryEntry(string Path, DateTimeOffset LastOpenedAt, ReadingPosition? Position,
        READING_MODE Mode = READING_MODE.READING, DateTimeOffset? AddedAt = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SectionReference? Section = null)
    {
        [JsonIgnore]
        public string FileName => System.IO.Path.GetFileName(Path);

        [JsonIgnore]
        public string Name => Section?.Title ?? FileName;

        [JsonIgnore]
        public string Details => Section is { } section ? $"{Path}\n{section.Title}" : AppText.Format("UiLastOpened", Path, LastOpenedAt.ToLocalTime());
    }

    internal sealed class DocumentLibraryStore
    {
        private readonly string STORE_PATH;
        private readonly bool SECTION_FAVORITES;

        public DocumentLibraryStore(string fileName, bool sectionFavorites = false)
        {
            STORE_PATH = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocShelf", fileName);
            SECTION_FAVORITES = sectionFavorites;
        }

        public DocumentLibraryEntry[] Load(out bool exists)
        {
            exists = true;
            DocumentLibraryEntry?[] entries;
            try
            {
                using var stream = new FileStream(STORE_PATH, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                entries = JsonSerializer.Deserialize<DocumentLibraryEntry?[]>(stream) ?? Array.Empty<DocumentLibraryEntry>();
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                exists = false;
                return Array.Empty<DocumentLibraryEntry>();
            }

            var normalizedEntries = new List<DocumentLibraryEntry>();
            var targets = new HashSet<(string Path, string? Anchor)>();
            foreach (DocumentLibraryEntry? entry in entries)
            {
                if (entry?.Path is not { } path || !Path.IsPathFullyQualified(path) || !LocalDocumentPaths.IsSupportedDocument(path))
                {
                    continue;
                }
                if (SECTION_FAVORITES && (LocalDocumentPaths.IsPlainText(path) || entry.Section is not { Anchor: { Length: > 0 }, Title: { Length: > 0 } }))
                {
                    continue;
                }

                try
                {
                    string fullPath = Path.GetFullPath(path);
                    SectionReference? section = SECTION_FAVORITES ? entry.Section : null;
                    if (targets.Add((fullPath.ToUpperInvariant(), section?.Anchor)))
                    {
                        READING_MODE mode = Enum.IsDefined(entry.Mode) ? entry.Mode : READING_MODE.READING;
                        normalizedEntries.Add(entry with { Path = fullPath, Mode = mode, Section = section });
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
                {
                    continue;
                }
            }

            return normalizedEntries.ToArray();
        }

        public void Save(IReadOnlyList<DocumentLibraryEntry> entries)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(STORE_PATH)!);
            string temporaryPath = $"{STORE_PATH}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, entries);
                }

                File.Move(temporaryPath, STORE_PATH, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
