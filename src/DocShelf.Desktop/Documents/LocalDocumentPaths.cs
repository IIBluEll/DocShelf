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
        private const int MACOS_GET_PATH = 50;
        private const int MACOS_PATH_MAX = 1024;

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
            if (!OperatingSystem.IsWindows())
            {
                string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
                string fullPath = Path.GetFullPath(path);
                string prefix = Path.EndsInDirectorySeparator(fullRoot) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;
                return fullPath.Equals(fullRoot, StringComparison.Ordinal) || fullPath.StartsWith(prefix, StringComparison.Ordinal);
            }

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
            string? finalPath;
            if (OperatingSystem.IsWindows())
            {
                finalPath = GetWindowsPath(handle);
            }
            else if (OperatingSystem.IsMacOS())
            {
                var path = new byte[MACOS_PATH_MAX];
                finalPath = GetMacFilePath(handle, MACOS_GET_PATH, path) == 0 ? DecodePath(path) : null;
                if (ResolveMacPath(root, path) == IntPtr.Zero)
                {
                    finalPath = null;
                }
                else
                {
                    root = DecodePath(path);
                }
            }
            else
            {
                finalPath = File.ResolveLinkTarget($"/proc/self/fd/{handle.DangerousGetHandle()}", false)?.FullName;
            }

            if (finalPath is null)
            {
                throw new UnauthorizedAccessException(AppText.Get("UiActualFileLocationUnknown"));
            }
            if (!IsWithin(root, finalPath))
            {
                throw new UnauthorizedAccessException(AppText.Get("UiOpenedFileOutsideAllowedPath"));
            }
        }

        private static string DecodePath(byte[] path)
        {
            int length = Array.IndexOf(path, (byte)0);
            return Encoding.UTF8.GetString(path, 0, length < 0 ? path.Length : length);
        }

        private static string? GetWindowsPath(SafeFileHandle handle)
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
                return null;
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

            return finalPath;
        }

        [DllImport("libSystem.B.dylib", EntryPoint = "fcntl", SetLastError = true)]
        private static extern int GetMacFilePath(SafeFileHandle handle, int command,
            IntPtr padding1, IntPtr padding2, IntPtr padding3, IntPtr padding4, IntPtr padding5, IntPtr padding6, [Out] byte[] path);

        private static int GetMacFilePath(SafeFileHandle handle, int command, byte[] path)
        {
            // Darwin ARM64 reads variadic arguments from the stack. Fixed arguments fill x2–x7 first.
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? GetMacFilePath(handle, command, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, path)
                : GetMacFilePathX64(handle, command, path);
        }

        [DllImport("libSystem.B.dylib", EntryPoint = "fcntl", SetLastError = true)]
        private static extern int GetMacFilePathX64(SafeFileHandle handle, int command, [Out] byte[] path);

        [DllImport("libSystem.B.dylib", EntryPoint = "realpath", SetLastError = true)]
        private static extern IntPtr ResolveMacPath([MarshalAs(UnmanagedType.LPUTF8Str)] string path, [Out] byte[] resolvedPath);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle fileHandle, StringBuilder filePath, uint capacity, uint flags);
    }
}
