using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DocShelf.Desktop
{
    internal sealed record DocumentLibraryEntry(string Path, DateTimeOffset LastOpenedAt, ReadingPosition? Position,
        READING_MODE Mode = READING_MODE.READING, DateTimeOffset? AddedAt = null)
    {
        [JsonIgnore]
        public string Name => System.IO.Path.GetFileName(Path);

        [JsonIgnore]
        public string Details => AppText.Format("UiLastOpened", Path, LastOpenedAt.ToLocalTime());
    }

    internal sealed class DocumentLibraryStore
    {
        private readonly string STORE_PATH;

        public DocumentLibraryStore(string fileName)
        {
            STORE_PATH = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocShelf", fileName);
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
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DocumentLibraryEntry? entry in entries)
            {
                if (entry?.Path is not { } path || !Path.IsPathFullyQualified(path) || !LocalDocumentPaths.IsSupportedDocument(path))
                {
                    continue;
                }

                try
                {
                    string fullPath = Path.GetFullPath(path);
                    if (paths.Add(fullPath))
                    {
                        READING_MODE mode = Enum.IsDefined(entry.Mode) ? entry.Mode : READING_MODE.READING;
                        normalizedEntries.Add(entry with { Path = fullPath, Mode = mode });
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
