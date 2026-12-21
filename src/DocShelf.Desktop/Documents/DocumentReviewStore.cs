using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DocShelf.Desktop
{
    internal sealed record DocumentVersion(string Text, DateTimeOffset CapturedAt, bool Recovered = false);
    internal sealed record DocumentReviewBaseline(string Text, DateTimeOffset ReviewedAt);

    internal sealed class DocumentReviewStore
    {
        private const int VERSION_LIMIT = 21;
        private readonly string STORE_DIRECTORY = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocShelf", "review-baselines");

        public bool Exists(string documentPath)
        {
            return File.Exists(GetStorePath(documentPath));
        }

        public DocumentVersion[] Load(string documentPath)
        {
            try
            {
                using var stream = new FileStream(GetStorePath(documentPath), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                using JsonDocument stored = JsonDocument.Parse(stream);
                JsonElement root = stored.RootElement;
                if (root.ValueKind == JsonValueKind.Array)
                {
                    DocumentVersion[]? versions = root.Deserialize<DocumentVersion[]>();
                    if (versions is null || Array.Exists(versions, version => version?.Text is null))
                    {
                        throw new JsonException();
                    }
                    return versions;
                }

                // The previous release stored a single comparison baseline at this path.
                if (root.ValueKind == JsonValueKind.Object && root.Deserialize<DocumentReviewBaseline>() is { Text: not null } baseline)
                {
                    return new[] { new DocumentVersion(NormalizeLineEndings(baseline.Text), baseline.ReviewedAt) };
                }
                throw new JsonException();
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return Array.Empty<DocumentVersion>();
            }
        }

        public bool Capture(string documentPath, string text, bool recovered, bool reset, bool initialize)
        {
            text = NormalizeLineEndings(text);
            Directory.CreateDirectory(STORE_DIRECTORY);
            string path = GetStorePath(documentPath);
            using var saveLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            DocumentVersion[] previous = reset ? Array.Empty<DocumentVersion>() : Load(documentPath);
            if (previous.Length > 0 && (initialize || previous[^1].Text == text))
            {
                return false;
            }

            int retained = Math.Min(previous.Length, VERSION_LIMIT - 1);
            var versions = new DocumentVersion[retained + 1];
            Array.Copy(previous, previous.Length - retained, versions, 0, retained);
            versions[^1] = new DocumentVersion(text, DateTimeOffset.UtcNow, retained > 0 && recovered);

            string temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, versions);
                }
                File.Move(temporaryPath, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
            return true;
        }

        private static string NormalizeLineEndings(string text)
        {
            return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        }

        private string GetStorePath(string documentPath)
        {
            string path = Path.GetFullPath(documentPath);
            if (OperatingSystem.IsWindows())
            {
                path = path.ToUpperInvariant();
            }

            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
            return Path.Combine(STORE_DIRECTORY, key + ".json");
        }
    }
}
