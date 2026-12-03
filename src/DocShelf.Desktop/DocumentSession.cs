using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DocShelf.Desktop
{
    internal enum READING_MODE
    {
        READING,
        SOURCE,
        SPLIT
    }

    internal sealed class DocumentTab
    {
        public DocumentTab(string path, string? readBoundary)
        {
            Path = path;
            ReadBoundary = readBoundary;
        }

        public string Path { get; }
        public string Name => System.IO.Path.GetFileName(Path);
        public string? ReadBoundary { get; set; }
        public READING_MODE Mode { get; set; }
        public ReadingPosition Position { get; set; } = new();
        public bool HasRendered { get; set; }
    }

    internal sealed record SavedDocumentTab(string Path, READING_MODE Mode, ReadingPosition? Position);
    internal sealed record DocumentSession(string? ActivePath, SavedDocumentTab[]? Tabs);

    internal sealed class DocumentSessionStore
    {
        private readonly string STORE_PATH = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocShelf", "session.json");

        public DocumentSession? Load()
        {
            try
            {
                using FileStream stream = File.OpenRead(STORE_PATH);
                DocumentSession? session = JsonSerializer.Deserialize<DocumentSession>(stream);
                if (session?.Tabs is not { } tabs)
                {
                    return session;
                }

                return session with
                {
                    Tabs = tabs.Where(tab => tab?.Path is { } path && Path.IsPathFullyQualified(path)
                        && LocalDocumentPaths.IsMarkdown(path) && File.Exists(path)).ToArray()
                };
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }
        }

        public void Save(DocumentSession session)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(STORE_PATH)!);
            string temporaryPath = $"{STORE_PATH}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, session);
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
