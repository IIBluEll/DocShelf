using System;
using System.Threading;
using Avalonia;

namespace DocShelf.Desktop
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            using var instance = new Mutex(initiallyOwned: false, SingleInstance.NAME);
            try
            {
                if (!instance.WaitOne(0))
                {
                    SingleInstance.ForwardDocument(args);
                    return;
                }
            }
            catch (AbandonedMutexException)
            {
                // The previous process exited without releasing the mutex. This process now owns it.
            }

            try
            {
                AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
            }
            finally
            {
                instance.ReleaseMutex();
            }
        }
    }
}
