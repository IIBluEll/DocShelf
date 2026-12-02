using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    internal sealed class WorkspaceStore
    {
        private static readonly HashSet<string> EXCLUDED_DIRECTORIES = new(StringComparer.OrdinalIgnoreCase)
        {
            ".git", ".vs", ".idea", "node_modules", "Library", "Temp", "obj", "Logs", "bin"
        };

        private readonly string STORE_PATH;

        public WorkspaceStore(string storePath)
        {
            STORE_PATH = storePath;
        }

        public async Task<IReadOnlyList<string>> Load_async()
        {
            try
            {
                using FileStream stream = File.OpenRead(STORE_PATH);
                string[] paths = await JsonSerializer.DeserializeAsync<string[]>(stream) ?? Array.Empty<string>();
                return paths.Where(path => !string.IsNullOrEmpty(path) && Path.IsPathFullyQualified(path))
                    .Select(path => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return Array.Empty<string>();
            }
        }

        public async Task Save_async(IReadOnlyList<string> paths)
        {
            string temporaryPath = STORE_PATH + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(STORE_PATH)!);
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
                {
                    await JsonSerializer.SerializeAsync(stream, paths, new JsonSerializerOptions { WriteIndented = true });
                }

                File.Move(temporaryPath, STORE_PATH, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

        public static IReadOnlyList<WorkspaceEntry> ListChildren(string directory, string root)
        {
            LocalDocumentPaths.EnsureWithinRoot(directory, root);
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            return new DirectoryInfo(directory).EnumerateFileSystemInfos("*", options)
                .Where(entry => entry is DirectoryInfo ? !EXCLUDED_DIRECTORIES.Contains(entry.Name) : LocalDocumentPaths.IsMarkdown(entry.Name))
                .Select(entry => new WorkspaceEntry(entry.FullName, entry.Name, entry is DirectoryInfo))
                .OrderByDescending(entry => entry.IsDirectory)
                .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
    }

    internal sealed record WorkspaceEntry(string Path, string Name, bool IsDirectory, bool IsRoot = false);
}
