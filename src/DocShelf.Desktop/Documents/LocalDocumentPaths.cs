using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DocShelf.Desktop
{
    internal static class LocalDocumentPaths
    {
        private const string PLAIN_TEXT_EXTENSION = ".txt";

        public static bool IsSupportedDocument(string path)
        {
            string extension = Path.GetExtension(path);
            return extension.Equals(".md", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".markdown", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(PLAIN_TEXT_EXTENSION, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsPlainText(string path)
        {
            return Path.GetExtension(path).Equals(PLAIN_TEXT_EXTENSION, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsWithin(string root, string path)
        {
            string relativePath = Path.GetRelativePath(root, path);
            return !Path.IsPathRooted(relativePath) && relativePath != ".."
                && !relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }

        public static string? ResolveRelative(string documentPath, string root, string url)
        {
            string relativePath = Uri.UnescapeDataString(url).Replace('/', Path.DirectorySeparatorChar);
            if (relativePath.Length == 0 || Path.IsPathRooted(relativePath)
                || relativePath.IndexOfAny(Path.GetInvalidPathChars()) >= 0
                || relativePath.IndexOfAny(new[] { ':', '?', '*', '"' }) >= 0)
            {
                return null;
            }

            try
            {
                string path = Path.GetFullPath(relativePath, Path.GetDirectoryName(documentPath)!);
                return IsWithin(root, path) ? path : null;
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
            {
                return null;
            }
        }

        public static FileStream OpenRead(string path, string? allowedRoot)
        {
            if (allowedRoot is not null)
            {
                EnsureWithinRoot(path, allowedRoot);
            }

            // Allow atomic replacement while reading, but wait if an editor is still writing this file.
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                bufferSize: 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            try
            {
                if (allowedRoot is not null)
                {
                    EnsureOpenedPathWithinRoot(stream.SafeFileHandle, allowedRoot);
                }

                return stream;
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        public static void EnsureWithinRoot(string path, string root)
        {
            if (!IsWithin(root, path))
            {
                throw new UnauthorizedAccessException(AppText.Get("UiOutsideAllowedDocumentPath"));
            }

            string current = root;
            RejectReparsePoint(current);
            string relativePath = Path.GetRelativePath(root, path);
            if (relativePath == ".")
            {
                return;
            }

            foreach (string segment in relativePath.Split(Path.DirectorySeparatorChar))
            {
                current = Path.Combine(current, segment);
                RejectReparsePoint(current);
            }
        }

        private static void RejectReparsePoint(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                throw new UnauthorizedAccessException(AppText.Get("UiFolderLinksUnsupported"));
            }
        }

        private static void EnsureOpenedPathWithinRoot(SafeFileHandle handle, string root)
        {
            const string EXTENDED_PATH_PREFIX = @"\\?\";
            const string EXTENDED_UNC_PREFIX = @"\\?\UNC\";
            var buffer = new StringBuilder(512);
            uint length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
            if (length >= buffer.Capacity)
            {
                buffer.EnsureCapacity((int)length + 1);
                length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
            }

            if (length == 0 || length >= buffer.Capacity)
            {
                throw new UnauthorizedAccessException(AppText.Get("UiActualFileLocationUnknown"));
            }

            string finalPath = buffer.ToString();
            if (finalPath.StartsWith(EXTENDED_UNC_PREFIX, StringComparison.OrdinalIgnoreCase))
            {
                finalPath = @"\\" + finalPath.Substring(EXTENDED_UNC_PREFIX.Length);
            }
            else if (finalPath.StartsWith(EXTENDED_PATH_PREFIX, StringComparison.Ordinal))
            {
                finalPath = finalPath.Substring(EXTENDED_PATH_PREFIX.Length);
            }

            if (!IsWithin(root, finalPath))
            {
                throw new UnauthorizedAccessException(AppText.Get("UiOpenedFileOutsideAllowedPath"));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle fileHandle, StringBuilder filePath, uint capacity, uint flags);
    }
}
