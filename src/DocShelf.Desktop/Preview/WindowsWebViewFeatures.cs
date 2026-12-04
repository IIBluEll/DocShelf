using System;
using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia.Platform;
using Microsoft.Web.WebView2.Core;

namespace DocShelf.Desktop
{
    [SupportedOSPlatform("windows")]
    internal static class WindowsWebViewFeatures
    {
        public static async Task PrintPdf_async(IWindowsWebView2PlatformHandle handle, PdfExportOptions options, string outputPath)
        {
            const double MILLIMETERS_PER_INCH = 25.4;
            var webView = CoreWebView2.CreateFromComICoreWebView2(handle.CoreWebView2);
            var settings = webView.Environment.CreatePrintSettings();
            settings.MediaSize = CoreWebView2PrintMediaSize.Custom;
            settings.PageWidth = options.PaperWidth / MILLIMETERS_PER_INCH;
            settings.PageHeight = options.PaperHeight / MILLIMETERS_PER_INCH;
            settings.Orientation = options.Landscape ? CoreWebView2PrintOrientation.Landscape : CoreWebView2PrintOrientation.Portrait;
            settings.MarginTop = options.MarginTop / MILLIMETERS_PER_INCH;
            settings.MarginRight = options.MarginRight / MILLIMETERS_PER_INCH;
            settings.MarginBottom = options.MarginBottom / MILLIMETERS_PER_INCH;
            settings.MarginLeft = options.MarginLeft / MILLIMETERS_PER_INCH;
            settings.ShouldPrintBackgrounds = true;
            settings.ShouldPrintHeaderAndFooter = false;

            if (!await webView.PrintToPdfAsync(outputPath, settings))
            {
                throw new IOException(AppText.Get("UiPdfGenerationFailed"));
            }
        }

        public static async Task<bool> TryOpenFindBar_async(IWindowsWebView2PlatformHandle handle, string term)
        {
            const int NO_INTERFACE = unchecked((int)0x80004002);
            try
            {
                var webView = CoreWebView2.CreateFromComICoreWebView2(handle.CoreWebView2);
                var options = webView.Environment.CreateFindOptions();
                options.FindTerm = term;
                await webView.Find.StartAsync(options);
                return true;
            }
            catch (Exception exception) when (exception is NotImplementedException || exception.HResult == NO_INTERFACE)
            {
                return false;
            }
        }
    }
}
