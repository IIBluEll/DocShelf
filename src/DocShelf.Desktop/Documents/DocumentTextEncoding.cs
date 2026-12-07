using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    internal static class DocumentTextEncoding
    {
        public static readonly Encoding UTF8_WITHOUT_BOM = new UTF8Encoding(false, true);
        private static readonly Encoding CP949 = CodePagesEncodingProvider.Instance.GetEncoding(
            949, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!;
        private static readonly Encoding[] BOM_ENCODINGS =
        {
            new UTF32Encoding(bigEndian: false, byteOrderMark: true, throwOnInvalidCharacters: true),
            new UTF32Encoding(bigEndian: true, byteOrderMark: true, throwOnInvalidCharacters: true),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true),
            new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true),
            new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true)
        };

        public static async Task<(T Value, Encoding Encoding)> Read_async<T>(Stream stream, Func<StreamReader, Task<T>> readAsync,
            CancellationToken token)
        {
            var prefix = new byte[4];
            int count = await stream.ReadAtLeastAsync(prefix, prefix.Length, throwOnEndOfStream: false, cancellationToken: token);
            Encoding encoding = DetectBom(prefix.AsSpan(0, count)) ?? UTF8_WITHOUT_BOM;
            stream.Position = 0;

            using (var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: false, leaveOpen: true))
            {
                try
                {
                    return (await readAsync(reader), encoding);
                }
                catch (DecoderFallbackException) when (encoding == UTF8_WITHOUT_BOM)
                {
                    token.ThrowIfCancellationRequested();
                }
            }

            stream.Position = 0;
            using var legacyReader = new StreamReader(stream, CP949, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            return (await readAsync(legacyReader), CP949);
        }

        public static string Validate(string text)
        {
            if (text.Contains('\0'))
            {
                throw new DecoderFallbackException();
            }

            return text;
        }

        private static Encoding? DetectBom(ReadOnlySpan<byte> prefix)
        {
            foreach (Encoding encoding in BOM_ENCODINGS)
            {
                if (prefix.StartsWith(encoding.Preamble))
                {
                    return encoding;
                }
            }

            return null;
        }
    }
}
