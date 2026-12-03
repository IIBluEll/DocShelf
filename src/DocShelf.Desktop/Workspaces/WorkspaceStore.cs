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
        public static IReadOnlyList<string> DefaultExcludedDirectories { get; } = Array.AsReadOnly(new[]
        {
            ".git", ".vs", ".idea", "node_modules", "Library", "Temp", "obj", "Logs", "bin"
        });

        private readonly string STORE_PATH;
        private readonly string EXCLUSIONS_PATH;

        public WorkspaceStore(string storePath)
        {
            STORE_PATH = storePath;
            EXCLUSIONS_PATH = Path.Combine(Path.GetDirectoryName(storePath)!, "workspace-exclusions.json");
        }

        public async Task<IReadOnlyList<string>> Load_async()
        {
            string[] paths = await LoadStrings_async(STORE_PATH) ?? Array.Empty<string>();
            return paths.Where(path => !string.IsNullOrEmpty(path) && Path.IsPathFullyQualified(path))
                .Select(path => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public async Task<IReadOnlySet<string>> LoadExclusions_async()
        {
            IReadOnlyList<string> names = await LoadStrings_async(EXCLUSIONS_PATH) ?? DefaultExcludedDirectories;
            return names.Where(IsValidExcludedDirectoryName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public static bool IsValidExcludedDirectoryName(string? name)
        {
            return !string.IsNullOrWhiteSpace(name) && name != "." && name != ".."
                && !name.EndsWith('.') && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        private static async Task<string[]?> LoadStrings_async(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                    bufferSize: 4096, useAsync: true);
                return await JsonSerializer.DeserializeAsync<string[]>(stream);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }
        }

        public Task Save_async(IReadOnlyList<string> paths) => SaveStrings_async(STORE_PATH, paths);

        public Task SaveExclusions_async(IReadOnlyList<string> names) => SaveStrings_async(EXCLUSIONS_PATH, names);

        private static async Task SaveStrings_async(string path, IReadOnlyList<string> values)
        {
            string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
                {
                    await JsonSerializer.SerializeAsync(stream, values, new JsonSerializerOptions { WriteIndented = true });
                }

                File.Move(temporaryPath, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

        public static IReadOnlyList<WorkspaceEntry> ListChildren(string directory, string root, IReadOnlySet<string> excludedDirectories)
        {
            LocalDocumentPaths.EnsureWithinRoot(directory, root);
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            return new DirectoryInfo(directory).EnumerateFileSystemInfos("*", options)
                .Where(entry => entry is DirectoryInfo ? !excludedDirectories.Contains(entry.Name) : LocalDocumentPaths.IsMarkdown(entry.Name))
                .Select(entry => new WorkspaceEntry(entry.FullName, entry.Name, entry is DirectoryInfo))
                .OrderByDescending(entry => entry.IsDirectory)
                .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
    }

    internal sealed record WorkspaceEntry(string Path, string Name, bool IsDirectory, bool IsRoot = false);
}
