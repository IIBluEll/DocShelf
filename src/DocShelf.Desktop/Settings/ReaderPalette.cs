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

        internal static (int Light, int Dark) GetAccentColors(APP_ACCENT accent) => accent switch
        {
            APP_ACCENT.BLUE => (0x2458AE, 0x9ABCFF),
            APP_ACCENT.SKY => (0x126386, 0x91D8FA),
            APP_ACCENT.MINT => (0x126A50, 0x88DEBA),
            APP_ACCENT.OLIVE => (0x4D641F, 0xC0D98B),
            APP_ACCENT.ORANGE => (0x984817, 0xFFBA88),
            APP_ACCENT.PINK => (0x9B3364, 0xFFABC9),
            APP_ACCENT.LILAC => (0x7442A2, 0xD7ADFA),
            _ => (0x5737C5, 0xC4ADFF)
        };

        public static void Apply(bool dark, APP_ACCENT accent)
        {
            int surface = dark ? 0x14151E : 0xFDFDFE;
            int chrome = dark ? 0x191A25 : 0xF0F0F7;
            int sidebar = dark ? 0x1C1D29 : 0xF4F3F9;
            int text = dark ? 0xF2F1F8 : 0x191923;
            int hover = dark ? 0x292B3C : 0xEBEAF3;
            var colors = GetAccentColors(accent);
            int accentText = dark ? colors.Dark : colors.Light;
            int selection = Blend(sidebar, accentText, dark ? 22 : 13);
            Set("ReaderSurface", surface);
            Set("ReaderChrome", chrome);
            Set("ReaderSidebar", sidebar);
            Set("ReaderInput", dark ? 0x242637 : 0xECEBF4);
            Set("ReaderBorder", dark ? 0x373849 : 0xDDDEEB);
            Set("ReaderText", text);
            Set("ReaderMuted", dark ? 0xB2B1C6 : 0x555466);
            Set("ReaderHover", hover);
            Set("ReaderSelected", selection);
            Set("ReaderAccent", accentText);
            Set("ReaderAccentBorder", Blend(sidebar, accentText, dark ? 51 : 31));
            Set("ReaderPrimary", colors.Light);
            Set("ReaderPrimaryHover", Blend(colors.Light, 0x000000, 13));
            Set("ReaderError", dark ? 0xFFB7AD : 0x9B3328);
            Set("ReaderSuccess", dark ? 0x56C985 : 0x11824A);
            Set(SystemColors.MenuBrushKey, sidebar);
            Set(SystemColors.MenuTextBrushKey, text);
            Set(SystemColors.WindowBrushKey, surface);
            Set(SystemColors.WindowTextBrushKey, text);
            Set(SystemColors.ControlBrushKey, chrome);
            Set(SystemColors.ControlTextBrushKey, text);
            Set(SystemColors.HighlightBrushKey, selection);
            Set(SystemColors.HighlightTextBrushKey, accentText);
            Set(SystemColors.InactiveSelectionHighlightBrushKey, hover);
            Set(SystemColors.InactiveSelectionHighlightTextBrushKey, text);
        }

        private static int Blend(int background, int foreground, int percentage)
        {
            int Channel(int shift) =>
                (((background >> shift) & 0xFF) * (100 - percentage) + ((foreground >> shift) & 0xFF) * percentage) / 100;
            return (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
        }

        private static void Set(object key, int rgb)
        {
            var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            brush.Freeze();
            Application.Current.Resources[key] = brush;
        }
    }
}
