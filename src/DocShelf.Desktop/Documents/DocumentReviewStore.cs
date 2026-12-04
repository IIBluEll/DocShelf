using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DocShelf.Desktop
{
    internal sealed record DocumentReviewBaseline(string Text, DateTimeOffset ReviewedAt);

    internal sealed class DocumentReviewStore
    {
        private readonly string STORE_DIRECTORY = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocShelf", "review-baselines");

        public bool Exists(string documentPath)
        {
            return File.Exists(GetStorePath(documentPath));
        }

        public DocumentReviewBaseline? Load(string documentPath)
        {
            try
            {
                using var stream = new FileStream(GetStorePath(documentPath), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                DocumentReviewBaseline? baseline = JsonSerializer.Deserialize<DocumentReviewBaseline>(stream);
                return baseline?.Text is not null ? baseline : throw new JsonException();
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }
        }

        public bool TryCreate(string documentPath, DocumentReviewBaseline baseline)
        {
            string path = GetStorePath(documentPath);
            if (File.Exists(path))
            {
                return false;
            }

            Directory.CreateDirectory(STORE_DIRECTORY);
            try
            {
                WriteBaseline(path, baseline, overwrite: false);
                return true;
            }
            catch (IOException) when (File.Exists(path))
            {
                return false;
            }
        }

        public void SaveConfirmedVersion(string documentPath, DocumentReviewBaseline baseline, DocumentReviewBaseline expectedBaseline)
        {
            Directory.CreateDirectory(STORE_DIRECTORY);
            string path = GetStorePath(documentPath);
            using var saveLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            if (Load(documentPath) != expectedBaseline)
            {
                return;
            }

            WriteBaseline(path, baseline, overwrite: true);
        }

        private static void WriteBaseline(string path, DocumentReviewBaseline baseline, bool overwrite)
        {
            string temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, baseline);
                }

                File.Move(temporaryPath, path, overwrite);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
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
