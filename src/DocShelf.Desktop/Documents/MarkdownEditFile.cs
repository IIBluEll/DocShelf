using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    internal sealed class MarkdownEditFile
    {
        private readonly Encoding ENCODING;
        private readonly string ORIGINAL_HASH;
        private readonly bool HAS_MIXED_NEW_LINES;

        public string Text { get; }
        public string NewLine { get; }

        private MarkdownEditFile(string text, Encoding encoding, string hash)
        {
            Text = text;
            ENCODING = encoding;
            ORIGINAL_HASH = hash;
            (NewLine, HAS_MIXED_NEW_LINES) = DetectNewLines(text);
        }

        public static async Task<MarkdownEditFile> Load_async(string path, string root)
        {
            using FileStream input = LocalDocumentPaths.OpenRead(path, root);
            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer);
            buffer.Position = 0;
            var (text, encoding) = await DocumentTextEncoding.Read_async(
                buffer, async reader => DocumentTextEncoding.Validate(await reader.ReadToEndAsync()), CancellationToken.None);
            return new MarkdownEditFile(text, encoding, GetHash(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
        }

        public async Task<(string Hash, string Text)?> TrySaveOriginal_async(string path, string root, string text)
        {
            byte[] bytes = Encode(text, ENCODING);
            string hash = GetHash(bytes);
            try
            {
                await Save_async(path, root, bytes, ORIGINAL_HASH);
                int preambleLength = ENCODING.Preamble.Length;
                return (hash, ENCODING.GetString(bytes, preambleLength, bytes.Length - preambleLength));
            }
            catch (Exception exception) when (exception is MarkdownEditConflictException or FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }
        }

        public Task SaveCopy_async(string path, string text)
        {
            byte[] bytes;
            try
            {
                bytes = Encode(text, ENCODING);
            }
            catch (EncoderFallbackException) when (ENCODING.CodePage == 949)
            {
                bytes = Encode(text, DocumentTextEncoding.UTF8_WITHOUT_BOM);
            }
            return Save_async(path, Path.GetDirectoryName(path)!, bytes, expectedHash: null);
        }

        public static async Task<string> ReadHash_async(string path, string root)
        {
            using FileStream input = LocalDocumentPaths.OpenRead(path, root);
            return Convert.ToHexString(await SHA256.HashDataAsync(input));
        }

        private byte[] Encode(string text, Encoding encoding)
        {
            if (text.Contains('\0'))
            {
                throw new EncoderFallbackException();
            }
            if (!HAS_MIXED_NEW_LINES)
            {
                text = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
                if (NewLine != "\n")
                {
                    text = text.Replace("\n", NewLine, StringComparison.Ordinal);
                }
            }

            int preambleLength = encoding.Preamble.Length;
            var bytes = new byte[preambleLength + encoding.GetByteCount(text)];
            encoding.Preamble.CopyTo(bytes);
            encoding.GetBytes(text.AsSpan(), bytes.AsSpan(preambleLength));
            return bytes;
        }

        private static (string NewLine, bool IsMixed) DetectNewLines(string text)
        {
            string? first = null;
            for (int index = 0; index < text.Length; index++)
            {
                if (text[index] is not ('\r' or '\n'))
                {
                    continue;
                }

                string current = text[index] == '\r' ? "\r" : "\n";
                if (current == "\r" && index + 1 < text.Length && text[index + 1] == '\n')
                {
                    current = "\r\n";
                    index++;
                }
                first ??= current;
                if (first != current)
                {
                    return (first, true);
                }
            }

            return (first ?? "\n", false);
        }

        private static string GetHash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

        private static async Task Save_async(string path, string root, byte[] bytes, string? expectedHash)
        {
            string folder = Path.GetDirectoryName(path)!;
            LocalDocumentPaths.EnsureWithinRoot(folder, root);
            string temporaryPath = Path.Combine(folder, $".docshelf-{Guid.NewGuid():N}.tmp");
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Options = FileOptions.Asynchronous
            };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            bool created = false;
            try
            {
                await using (var output = new FileStream(temporaryPath, options))
                {
                    created = true;
                    await output.WriteAsync(bytes.AsMemory());
                    await Task.Run(() => output.Flush(flushToDisk: true));
                }

                if (expectedHash is null)
                {
                    LocalDocumentPaths.EnsureWithinRoot(folder, root);
                    File.Move(temporaryPath, path, overwrite: false);
                }
                else
                {
                    LocalDocumentPaths.EnsureWithinRoot(path, root);
                    if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                    {
                        throw new UnauthorizedAccessException(AppText.Get("UiEditReadOnly"));
                    }
                    if (!OperatingSystem.IsWindows())
                    {
                        File.SetUnixFileMode(temporaryPath, File.GetUnixFileMode(path));
                    }
                    if (await ReadHash_async(path, root) != expectedHash)
                    {
                        throw new MarkdownEditConflictException();
                    }

                    LocalDocumentPaths.EnsureWithinRoot(path, root);
                    File.Replace(temporaryPath, path, destinationBackupFileName: null);
                }
                created = false;
            }
            finally
            {
                if (created)
                {
                    try
                    {
                        LocalDocumentPaths.EnsureWithinRoot(temporaryPath, root);
                        File.Delete(temporaryPath);
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        System.Diagnostics.Trace.TraceWarning("DocShelf could not remove the temporary Markdown file. {0}", exception.Message);
                    }
                }
            }
        }

        private sealed class MarkdownEditConflictException : IOException
        {
        }
    }
}
