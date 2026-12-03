using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace DocShelf.Desktop
{
    internal static class MacPdfPrinter
    {
        private const string OBJC_LIBRARY = "/usr/lib/libobjc.A.dylib";
        private const string APPKIT_LIBRARY = "/System/Library/Frameworks/AppKit.framework/AppKit";
        private const double POINTS_PER_MILLIMETER = 72.0 / 25.4;

        public static void Save(IAppleWKWebViewPlatformHandle webView, PdfExportOptions options, string path)
        {
            IntPtr appKit = NativeLibrary.Load(APPKIT_LIBRARY);
            IntPtr printInfo = IntPtr.Zero;
            try
            {
                printInfo = Send(Send(GetClass("NSPrintInfo"), Selector("sharedPrintInfo")), Selector("copy"));
                SetSize(printInfo, Selector("setPaperSize:"), new PaperSize(options.PaperWidth * POINTS_PER_MILLIMETER,
                    options.PaperHeight * POINTS_PER_MILLIMETER));
                SendArgument(printInfo, Selector("setOrientation:"), (IntPtr)(options.Landscape ? 1 : 0));
                SetNumber(printInfo, Selector("setTopMargin:"), options.MarginTop * POINTS_PER_MILLIMETER);
                SetNumber(printInfo, Selector("setRightMargin:"), options.MarginRight * POINTS_PER_MILLIMETER);
                SetNumber(printInfo, Selector("setBottomMargin:"), options.MarginBottom * POINTS_PER_MILLIMETER);
                SetNumber(printInfo, Selector("setLeftMargin:"), options.MarginLeft * POINTS_PER_MILLIMETER);

                IntPtr saveJob = Marshal.ReadIntPtr(NativeLibrary.GetExport(appKit, "NSPrintSaveJob"));
                IntPtr saveKey = Marshal.ReadIntPtr(NativeLibrary.GetExport(appKit, "NSPrintJobSavingURL"));
                SendArgument(printInfo, Selector("setJobDisposition:"), saveJob);
                IntPtr pathString = StringFromUtf8(GetClass("NSString"), Selector("stringWithUTF8String:"), path);
                IntPtr url = SendArgument(GetClass("NSURL"), Selector("fileURLWithPath:"), pathString);
                SetObject(Send(printInfo, Selector("printSettings")), Selector("setObject:forKey:"), url, saveKey);

                IntPtr operation = SendArgument(webView.WKWebView, Selector("printOperationWithPrintInfo:"), printInfo);
                SendArgument(operation, Selector("setShowsPrintPanel:"), IntPtr.Zero);
                SendArgument(operation, Selector("setShowsProgressPanel:"), IntPtr.Zero);
                if (Run(operation, Selector("runOperation")) == 0 || !File.Exists(path))
                {
                    throw new IOException(AppText.Get("UiPdfGenerationFailed"));
                }
            }
            finally
            {
                if (printInfo != IntPtr.Zero)
                {
                    Send(printInfo, Selector("release"));
                }
                NativeLibrary.Free(appKit);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private readonly struct PaperSize
        {
            private readonly double WIDTH;
            private readonly double HEIGHT;

            public PaperSize(double width, double height)
            {
                WIDTH = width;
                HEIGHT = height;
            }
        }

        [DllImport(OBJC_LIBRARY, EntryPoint = "objc_getClass")]
        private static extern IntPtr GetClass(string name);

        [DllImport(OBJC_LIBRARY, EntryPoint = "sel_registerName")]
        private static extern IntPtr Selector(string name);

        [DllImport(OBJC_LIBRARY, EntryPoint = "objc_msgSend")]
        private static extern IntPtr Send(IntPtr target, IntPtr selector);

        [DllImport(OBJC_LIBRARY, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendArgument(IntPtr target, IntPtr selector, IntPtr argument);

        [DllImport(OBJC_LIBRARY, EntryPoint = "objc_msgSend")]
        private static extern IntPtr StringFromUtf8(IntPtr target, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

        [DllImport(OBJC_LIBRARY, EntryPoint = "objc_msgSend")]
        private static extern void SetObject(IntPtr target, IntPtr selector, IntPtr value, IntPtr key);

        [DllImport(OBJC_LIBRARY, EntryPoint = "objc_msgSend")]
        private static extern void SetNumber(IntPtr target, IntPtr selector, double value);

        [DllImport(OBJC_LIBRARY, EntryPoint = "objc_msgSend")]
        private static extern void SetSize(IntPtr target, IntPtr selector, PaperSize size);

        [DllImport(OBJC_LIBRARY, EntryPoint = "objc_msgSend")]
        private static extern byte Run(IntPtr target, IntPtr selector);
    }
}
