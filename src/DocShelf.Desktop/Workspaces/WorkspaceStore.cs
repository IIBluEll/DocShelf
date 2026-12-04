using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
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

        public async Task<IReadOnlyList<RegisteredWorkspace>> Load_async()
        {
            JsonElement[] entries = await LoadValue_async<JsonElement[]>(STORE_PATH) ?? Array.Empty<JsonElement>();
            var workspaces = new List<RegisteredWorkspace>();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement entry in entries)
            {
                RegisteredWorkspace? workspace = entry.ValueKind switch
                {
                    JsonValueKind.String => new RegisteredWorkspace(entry.GetString()!),
                    JsonValueKind.Object => entry.Deserialize<RegisteredWorkspace>(),
                    _ => null
                };
                if (workspace is null || string.IsNullOrEmpty(workspace.Path) || !Path.IsPathFullyQualified(workspace.Path))
                {
                    continue;
                }

                string normalizedPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(workspace.Path));
                if (paths.Add(normalizedPath))
                {
                    string? name = RegisteredWorkspace.NormalizeName(workspace.CustomName);
                    workspaces.Add(new RegisteredWorkspace(normalizedPath, name));
                }
            }
            return workspaces;
        }

        public async Task<IReadOnlySet<string>> LoadExclusions_async()
        {
            IReadOnlyList<string> names = await LoadValue_async<string[]>(EXCLUSIONS_PATH) ?? DefaultExcludedDirectories;
            return names.Where(IsValidExcludedDirectoryName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public static bool IsValidExcludedDirectoryName(string? name)
        {
            return !string.IsNullOrWhiteSpace(name) && name != "." && name != ".."
                && !name.EndsWith('.') && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        private static async Task<T?> LoadValue_async<T>(string path) where T : class
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                    bufferSize: 4096, useAsync: true);
                return await JsonSerializer.DeserializeAsync<T>(stream);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }
        }

        public Task Save_async(IReadOnlyList<RegisteredWorkspace> workspaces) => SaveValue_async(STORE_PATH, workspaces);

        public Task SaveExclusions_async(IReadOnlyList<string> names) => SaveValue_async(EXCLUSIONS_PATH, names);

        private static async Task SaveValue_async<T>(string path, T value)
        {
            string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
                {
                    await JsonSerializer.SerializeAsync(stream, value, new JsonSerializerOptions { WriteIndented = true });
                }

                File.Move(temporaryPath, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

        public static WorkspaceSnapshot ScanDocuments(string root, IReadOnlySet<string> excludedDirectories, bool showFoldersWithoutDocuments, CancellationToken token)
        {
            var folders = new Dictionary<string, IReadOnlyList<WorkspaceEntry>>(StringComparer.Ordinal);
            var pending = new Stack<(string Path, IReadOnlyList<WorkspaceEntry>? Children)>();
            pending.Push((root, null));
            int documentCount = 0;
            bool skippedFolders = false;

            while (pending.TryPop(out var folder))
            {
                token.ThrowIfCancellationRequested();
                IReadOnlyList<WorkspaceEntry>? children = folder.Children;
                if (children is null)
                {
                    try
                    {
                        children = ListChildren(folder.Path, root, excludedDirectories);
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                    {
                        skippedFolders = true;
                        continue;
                    }

                    // Collect each folder after its descendants so empty branches can be omitted.
                    pending.Push((folder.Path, children));
                    foreach (WorkspaceEntry child in children)
                    {
                        if (child.IsDirectory)
                        {
                            pending.Push((child.Path, null));
                        }
                    }
                    continue;
                }

                var visibleChildren = new List<WorkspaceEntry>();
                foreach (WorkspaceEntry child in children)
                {
                    if (!child.IsDirectory)
                    {
                        documentCount++;
                        visibleChildren.Add(child);
                    }
                    else if (folders.ContainsKey(child.Path))
                    {
                        visibleChildren.Add(child);
                    }
                }
                if (showFoldersWithoutDocuments || visibleChildren.Count > 0)
                {
                    folders[folder.Path] = visibleChildren;
                }
            }

            return new WorkspaceSnapshot(folders, documentCount, skippedFolders);
        }

        public static IReadOnlyList<WorkspaceEntry> ListChildren(string directory, string root, IReadOnlySet<string> excludedDirectories)
        {
            LocalDocumentPaths.EnsureWithinRoot(directory, root);
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            return new DirectoryInfo(directory).EnumerateFileSystemInfos("*", options)
                .Where(entry => entry is DirectoryInfo ? !excludedDirectories.Contains(entry.Name) : LocalDocumentPaths.IsSupportedDocument(entry.Name))
                .Select(entry => new WorkspaceEntry(entry.FullName, entry.Name, entry is DirectoryInfo))
                .OrderByDescending(entry => entry.IsDirectory)
                .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
    }

    internal sealed record RegisteredWorkspace(string Path, string? CustomName = null)
    {
        [JsonIgnore]
        public string DisplayName => CustomName ?? GetFolderName(Path);

        public static string GetFolderName(string path)
        {
            string name = System.IO.Path.GetFileName(path);
            return name.Length == 0 ? path : name;
        }

        public static string? NormalizeName(string? name)
        {
            return string.IsNullOrWhiteSpace(name) ? null : name.Replace('\r', ' ').Replace('\n', ' ').Trim();
        }
    }

    internal sealed record WorkspaceEntry(string Path, string Name, bool IsDirectory, bool IsRoot = false);
    internal sealed record WorkspaceSnapshot(IReadOnlyDictionary<string, IReadOnlyList<WorkspaceEntry>> Folders, int DocumentCount, bool SkippedFolders);
}
