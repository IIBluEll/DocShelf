using System;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace DocShelf.Desktop
{
    internal static class ReaderPalette
    {
        public static bool IsDark(APP_THEME theme)
        {
            if (theme != APP_THEME.SYSTEM)
            {
                return theme == APP_THEME.DARK;
            }

            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
            {
                return false;
            }
        }

        public static void Apply(bool dark)
        {
            Set("ReaderSurface", dark ? 0x171B22 : 0xFDFDFE);
            Set("ReaderChrome", dark ? 0x232932 : 0xEDF0F3);
            Set("ReaderSidebar", dark ? 0x1F252E : 0xF4F7FA);
            Set("ReaderInput", dark ? 0x252D38 : 0xEBEFF3);
            Set("ReaderBorder", dark ? 0x384351 : 0xDAE3EE);
            Set("ReaderText", dark ? 0xE5EAF2 : 0x2E3B50);
            Set("ReaderMuted", dark ? 0xA4B1C2 : 0x627692);
            Set("ReaderHover", dark ? 0x293342 : 0xEAF0F7);
            Set("ReaderSelected", dark ? 0x2D405A : 0xDEE7F4);
            Set("ReaderAccent", dark ? 0x92C5FF : 0x245A99);
            Set("ReaderPrimary", dark ? 0x34445A : 0x303E52);
            Set("ReaderPrimaryHover", dark ? 0x405572 : 0x425675);
            Set("ReaderError", dark ? 0xFFB7AD : 0x9B3328);
            Set("ReaderSuccess", dark ? 0x56C985 : 0x11824A);
            Set(SystemColors.MenuBrushKey, dark ? 0x232932 : 0xFDFDFE);
            Set(SystemColors.MenuTextBrushKey, dark ? 0xE5EAF2 : 0x2E3B50);
            Set(SystemColors.WindowBrushKey, dark ? 0x171B22 : 0xFDFDFE);
            Set(SystemColors.WindowTextBrushKey, dark ? 0xE5EAF2 : 0x2E3B50);
            Set(SystemColors.ControlBrushKey, dark ? 0x232932 : 0xEDF0F3);
            Set(SystemColors.ControlTextBrushKey, dark ? 0xE5EAF2 : 0x2E3B50);
            Set(SystemColors.HighlightBrushKey, dark ? 0x2D405A : 0xDEE7F4);
            Set(SystemColors.HighlightTextBrushKey, dark ? 0xE5EAF2 : 0x245A99);
            Set(SystemColors.InactiveSelectionHighlightBrushKey, dark ? 0x293342 : 0xEAF0F7);
            Set(SystemColors.InactiveSelectionHighlightTextBrushKey, dark ? 0xE5EAF2 : 0x2E3B50);
        }

        private static void Set(object key, int rgb)
        {
            var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            brush.Freeze();
            Application.Current.Resources[key] = brush;
        }
    }
}
