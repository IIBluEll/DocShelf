using System;
using System.IO;
using System.Text.Json;

namespace DocShelf.Desktop
{
    internal enum APP_LANGUAGE { SYSTEM, KOREAN, ENGLISH }
    internal enum STARTUP_VIEW { HOME, LAST_DOCUMENT }
    internal enum APP_THEME { SYSTEM, LIGHT, DARK }
    internal enum APP_ACCENT { PURPLE, BLUE, SKY, MINT, OLIVE, ORANGE, PINK, LILAC }
    internal enum DOCUMENT_STYLE { CLEAN, DEVELOPER, PAPER }
    internal enum READER_FONT { SYSTEM, SANS_SERIF, SERIF }
    internal enum CODE_THEME { DOCUMENT, LIGHT, DARK }
    internal enum CODE_FONT { CONSOLAS, CASCADIA_CODE }

    internal sealed record ReaderSettings
    {
        public APP_LANGUAGE Language { get; init; } = APP_LANGUAGE.SYSTEM;
        public STARTUP_VIEW StartupView { get; init; } = STARTUP_VIEW.HOME;
        public APP_THEME Theme { get; init; } = APP_THEME.SYSTEM;
        public APP_ACCENT Accent { get; init; } = APP_ACCENT.PURPLE;
        public DOCUMENT_STYLE Style { get; init; } = DOCUMENT_STYLE.CLEAN;
        public READER_FONT Font { get; init; } = READER_FONT.SYSTEM;
        public CODE_THEME CodeTheme { get; init; } = CODE_THEME.DOCUMENT;
        public CODE_FONT CodeFont { get; init; } = CODE_FONT.CONSOLAS;
        public int FontSize { get; init; } = 16;
        public double LineHeight { get; init; } = 1.7;
        public int ContentWidth { get; init; } = 960;
        public bool LineNumbers { get; init; }
        public bool ShowToc { get; init; } = true;
        public bool AutoRefresh { get; init; } = true;
        public bool RestoreSession { get; init; } = true;
        public bool ShowFoldersWithoutDocuments { get; init; }
        public bool KeepExportCodeHighlight { get; init; } = true;

        public ReaderSettings Normalize()
        {
            return this with
            {
                Language = Enum.IsDefined(Language) ? Language : APP_LANGUAGE.SYSTEM,
                StartupView = Enum.IsDefined(StartupView) ? StartupView : STARTUP_VIEW.HOME,
                Theme = Enum.IsDefined(Theme) ? Theme : APP_THEME.SYSTEM,
                Accent = Enum.IsDefined(Accent) ? Accent : APP_ACCENT.PURPLE,
                Style = Enum.IsDefined(Style) ? Style : DOCUMENT_STYLE.CLEAN,
                Font = Enum.IsDefined(Font) ? Font : READER_FONT.SYSTEM,
                CodeTheme = Enum.IsDefined(CodeTheme) ? CodeTheme : CODE_THEME.DOCUMENT,
                CodeFont = Enum.IsDefined(CodeFont) ? CodeFont : CODE_FONT.CONSOLAS,
                FontSize = Math.Clamp(FontSize, 12, 26),
                LineHeight = double.IsFinite(LineHeight) ? Math.Clamp(LineHeight, 1.2, 2.2) : 1.7,
                ContentWidth = Math.Clamp(ContentWidth, 600, 1600)
            };
        }
    }

    internal sealed record DocumentAppearance(string Palette, string Font, string CodePalette,
        int FontSize, double LineHeight, int ContentWidth, bool LineNumbers, string LinkColor, string CodeFontFamily)
    {
        public string GetBackgroundColor() => Palette switch
        {
            "dark" => "#14151e",
            "paper" => "#fcfaf4",
            _ => "#fdfdfe"
        };

        public static DocumentAppearance From(ReaderSettings settings, bool dark)
        {
            bool documentDark = settings.Style == DOCUMENT_STYLE.DEVELOPER || (settings.Style == DOCUMENT_STYLE.CLEAN && dark);
            bool codeDark = settings.CodeTheme == CODE_THEME.DARK || (settings.CodeTheme == CODE_THEME.DOCUMENT && documentDark);
            string palette = settings.Style == DOCUMENT_STYLE.PAPER ? "paper" : documentDark ? "dark" : "light";
            var colors = ReaderPalette.GetAccentColors(settings.Accent);
            int linkColor = documentDark ? colors.Dark : colors.Light;
            string codeFont = settings.CodeFont == CODE_FONT.CASCADIA_CODE
                ? "Cascadia Code, Consolas, Malgun Gothic, monospace" : "Consolas, Malgun Gothic, monospace";
            return new DocumentAppearance(palette, settings.Font.ToString().ToLowerInvariant(), codeDark ? "dark" : "light",
                settings.FontSize, settings.LineHeight, settings.ContentWidth,
                settings.LineNumbers, $"#{linkColor:X6}", codeFont);
        }
    }

    internal sealed class ReaderSettingsStore
    {
        private readonly string STORE_PATH = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocShelf", "settings.json");

        public ReaderSettings Load()
        {
            try
            {
                using var stream = new FileStream(STORE_PATH, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                return JsonSerializer.Deserialize<ReaderSettings>(stream)?.Normalize() ?? new ReaderSettings();
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return new ReaderSettings();
            }
        }

        public void Save(ReaderSettings settings)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(STORE_PATH)!);
            string temporaryPath = $"{STORE_PATH}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, settings);
                }

                File.Move(temporaryPath, STORE_PATH, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
