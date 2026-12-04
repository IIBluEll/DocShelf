using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    internal static class SingleInstance
    {
        private const int MAX_PATH_BYTES = 128 * 1024;
        private static readonly TimeSpan REQUEST_TIMEOUT = TimeSpan.FromSeconds(2);
        public static readonly string NAME = GetInstanceName();

        private static string GetInstanceName()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (OperatingSystem.IsWindows())
            {
                using var process = Process.GetCurrentProcess();
                profile = $"{profile.ToUpperInvariant()}:{process.SessionId}";
            }

            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(profile));
            return "DocShelf-" + Convert.ToHexString(hash.AsSpan(0, 12));
        }

        public static void ForwardDocument(string[] args)
        {
            if (args.Length != 1 || !LocalDocumentPaths.IsSupportedDocument(args[0]))
            {
                return;
            }

            try
            {
                byte[] path = Encoding.UTF8.GetBytes(Path.GetFullPath(args[0]));
                if (path.Length > MAX_PATH_BYTES)
                {
                    return;
                }

                using var timeout = new CancellationTokenSource(REQUEST_TIMEOUT);
                using var pipe = new NamedPipeClientStream(".", NAME, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                pipe.ConnectAsync(timeout.Token).GetAwaiter().GetResult();
                pipe.WriteAsync(path.AsMemory(), timeout.Token).AsTask().GetAwaiter().GetResult();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
                or OperationCanceledException or TimeoutException)
            {
                Trace.TraceWarning("DocShelf could not forward the document to the running instance. {0}", exception.Message);
            }
        }

        public static async Task ListenForDocuments_async(Action<string> onDocument, CancellationToken token)
        {
            var buffer = new byte[MAX_PATH_BYTES + 1];
            try
            {
                while (!token.IsCancellationRequested)
                {
                    using var pipe = new NamedPipeServerStream(NAME, PipeDirection.In, maxNumberOfServerInstances: 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                    try
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                        timeout.CancelAfter(REQUEST_TIMEOUT);
                        int length = await pipe.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false,
                            cancellationToken: timeout.Token).ConfigureAwait(false);
                        if (length > 0 && length <= MAX_PATH_BYTES)
                        {
                            string path = Encoding.UTF8.GetString(buffer, 0, length);
                            if (Path.IsPathFullyQualified(path) && LocalDocumentPaths.IsSupportedDocument(path))
                            {
                                onDocument(Path.GetFullPath(path));
                            }
                        }
                    }
                    catch (Exception exception) when (exception is IOException or ArgumentException or OperationCanceledException)
                    {
                        // An incomplete request does not stop listening for the next launch.
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                Trace.TraceWarning("DocShelf could not listen for documents from another launch. {0}", exception.Message);
            }
        }
    }
}
