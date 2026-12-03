using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    internal sealed record HtmlExportBody(string Id, string Html, int FailedDiagrams);

    internal static class HtmlDocumentExporter
    {
        private const int IMAGE_BUFFER_SIZE = 12 * 1024;
        private const string EXPORT_STYLES = "\nimg[data-image-unavailable] { min-width: 2em; padding: 0.25em; border: 1px dashed var(--line); }";

        public static async Task<int> Save_async(string destination, PreviewPage page, string allowedRoot,
            DocumentAppearance appearance, HtmlExportBody body, bool overwrite, CancellationToken token)
        {
            string cssPath = Path.Combine(AppContext.BaseDirectory, "WebAssets", "viewer.css");
            string css = await File.ReadAllTextAsync(cssPath, token);
            string title = WebUtility.HtmlEncode(Path.GetFileNameWithoutExtension(page.DocumentPath));
            string lineNumbers = appearance.LineNumbers ? "true" : "false";
            string header = FormattableString.Invariant($@"<!doctype html>
<html lang=""{AppText.LanguageCode}"" data-palette=""{appearance.Palette}"" data-code=""{appearance.CodePalette}"" data-font=""{appearance.Font}""
      data-line-numbers=""{lineNumbers}"" style=""--reader-size:{appearance.FontSize}px;--reader-leading:{appearance.LineHeight};--reader-width:{appearance.ContentWidth}px;--link:{appearance.LinkColor};--code-font:{appearance.CodeFontFamily}"">
<head>
  <meta charset=""utf-8"">
  <meta name=""viewport"" content=""width=device-width, initial-scale=1"">
  <meta http-equiv=""Content-Security-Policy"" content=""default-src 'none'; img-src data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'"">
  <title>{title}</title>
  <style>
");

            string temporaryPath = $"{destination}.{Guid.NewGuid():N}.tmp";
            try
            {
                int missingImages;
                await using (var output = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    bufferSize: 4096, useAsync: true))
                await using (var writer = new StreamWriter(output, new UTF8Encoding(false), bufferSize: 4096, leaveOpen: true))
                {
                    await writer.WriteAsync(header.AsMemory(), token);
                    await writer.WriteAsync(css.AsMemory(), token);
                    await writer.WriteAsync(EXPORT_STYLES.AsMemory(), token);
                    await writer.WriteAsync("\n  </style>\n</head>\n<body>\n".AsMemory(), token);
                    missingImages = await WriteBody_async(writer, page, allowedRoot, body, token);
                    await writer.WriteAsync("\n</body>\n</html>\n".AsMemory(), token);
                }

                token.ThrowIfCancellationRequested();
                File.Move(temporaryPath, destination, overwrite);
                return missingImages;
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

        private static async Task<int> WriteBody_async(StreamWriter writer, PreviewPage page, string allowedRoot,
            HtmlExportBody body, CancellationToken token)
        {
            // Only image placeholders generated for this export can be replaced.
            var marker = new Regex("data-docshelf-export-image=\"" + Regex.Escape(body.Id) + ":([0-9]+)\"", RegexOptions.CultureInvariant);
            var bytes = new byte[IMAGE_BUFFER_SIZE];
            var encoded = new char[IMAGE_BUFFER_SIZE / 3 * 4];
            int previousEnd = 0;
            int missingImages = 0;
            foreach (Match match in marker.Matches(body.Html))
            {
                await writer.WriteAsync(body.Html.AsMemory(previousEnd, match.Index - previousEnd), token);
                if (!int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                    || index >= page.Images.Count)
                {
                    throw new InvalidDataException(AppText.Get("UiInvalidExportImagePath"));
                }

                PreviewImage image = page.Images[index];
                using FileStream? source = TryOpenImage(image.Path, allowedRoot);
                if (source is null || source.Length == 0)
                {
                    await writer.WriteAsync("data-image-unavailable=\"true\"".AsMemory(), token);
                    missingImages++;
                }
                else
                {
                    await writer.WriteAsync($"src=\"data:{image.ContentType};base64,".AsMemory(), token);
                    int length;
                    while ((length = await source.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, cancellationToken: token)) > 0)
                    {
                        int count = Convert.ToBase64CharArray(bytes, 0, length, encoded, 0);
                        await writer.WriteAsync(encoded.AsMemory(0, count), token);
                    }
                    await writer.WriteAsync("\"".AsMemory(), token);
                }

                previousEnd = match.Index + match.Length;
            }

            await writer.WriteAsync(body.Html.AsMemory(previousEnd), token);
            return missingImages;
        }

        private static FileStream? TryOpenImage(string path, string allowedRoot)
        {
            try
            {
                return LocalDocumentPaths.OpenRead(path, allowedRoot);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
