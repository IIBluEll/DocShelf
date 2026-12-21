using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace DocShelf.Desktop
{
    internal static class SingleInstance
    {
        private const int MAX_PATH_BYTES = 128 * 1024;
        private const string ACTIVATE_WINDOW = "\0";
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

        public static void ForwardLaunch(string[] args)
        {
            if (args.Length > 1 || (args.Length == 1 && !LocalDocumentPaths.IsSupportedDocument(args[0])))
            {
                return;
            }

            try
            {
                string request = args.Length == 0 ? ACTIVATE_WINDOW : Path.GetFullPath(args[0]);
                byte[] payload = Encoding.UTF8.GetBytes(request);
                if (payload.Length > MAX_PATH_BYTES)
                {
                    return;
                }

                using var timeout = new CancellationTokenSource(REQUEST_TIMEOUT);
                using var pipe = new NamedPipeClientStream(".", NAME, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                pipe.ConnectAsync(timeout.Token).GetAwaiter().GetResult();
                if (OperatingSystem.IsWindows() && GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint processId))
                {
                    AllowSetForegroundWindow(processId);
                }
                pipe.WriteAsync(payload.AsMemory(), timeout.Token).AsTask().GetAwaiter().GetResult();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
                or OperationCanceledException or TimeoutException)
            {
                Trace.TraceWarning("DocShelf could not notify the running instance. {0}", exception.Message);
            }
        }

        public static async Task ListenForLaunches_async(Action<string?> onLaunch, CancellationToken token)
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
                            string request = Encoding.UTF8.GetString(buffer, 0, length);
                            if (request == ACTIVATE_WINDOW)
                            {
                                onLaunch(null);
                            }
                            else if (Path.IsPathFullyQualified(request) && LocalDocumentPaths.IsSupportedDocument(request))
                            {
                                onLaunch(Path.GetFullPath(request));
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
                Trace.TraceWarning("DocShelf could not listen for requests from another launch. {0}", exception.Message);
            }
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowSetForegroundWindow(uint processId);
    }
}
