using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    internal sealed class MarkdownEditFile
    {
        private static readonly Encoding[] BOM_ENCODINGS =
        {
            new UTF32Encoding(bigEndian: false, byteOrderMark: true, throwOnInvalidCharacters: true),
            new UTF32Encoding(bigEndian: true, byteOrderMark: true, throwOnInvalidCharacters: true),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true),
            new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true),
            new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true)
        };
        private static readonly Encoding UTF8_WITHOUT_BOM = new UTF8Encoding(false, true);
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
            return Decode(buffer.ToArray());
        }

        public async Task<(string Hash, string Text)?> TrySaveOriginal_async(string path, string root, string text)
        {
            byte[] bytes = Encode(text);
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
            return Save_async(path, Path.GetDirectoryName(path)!, Encode(text), expectedHash: null);
        }

        public static async Task<string> ReadHash_async(string path, string root)
        {
            using FileStream input = LocalDocumentPaths.OpenRead(path, root);
            return Convert.ToHexString(await SHA256.HashDataAsync(input));
        }

        private static MarkdownEditFile Decode(byte[] bytes)
        {
            Encoding encoding = UTF8_WITHOUT_BOM;
            foreach (Encoding candidate in BOM_ENCODINGS)
            {
                if (bytes.AsSpan().StartsWith(candidate.Preamble))
                {
                    encoding = candidate;
                    break;
                }
            }

            string text = encoding.GetString(bytes, encoding.Preamble.Length, bytes.Length - encoding.Preamble.Length);
            if (text.Contains('\0'))
            {
                throw new DecoderFallbackException();
            }

            return new MarkdownEditFile(text, encoding, GetHash(bytes));
        }

        private byte[] Encode(string text)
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

            int preambleLength = ENCODING.Preamble.Length;
            var bytes = new byte[preambleLength + ENCODING.GetByteCount(text)];
            ENCODING.Preamble.CopyTo(bytes);
            ENCODING.GetBytes(text.AsSpan(), bytes.AsSpan(preambleLength));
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

        private static string GetHash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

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
