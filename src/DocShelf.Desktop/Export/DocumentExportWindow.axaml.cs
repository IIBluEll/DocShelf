using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Platform.Storage;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    internal sealed record PdfExportOptions(bool Letter, bool Landscape, DOCUMENT_STYLE Style,
        double MarginTop, double MarginRight, double MarginBottom, double MarginLeft, bool PageNumbers)
    {
        public double PaperWidth => Letter ? 215.9 : 210;
        public double PaperHeight => Letter ? 279.4 : 297;
        public double ContentWidth => (Landscape ? PaperHeight : PaperWidth) - MarginLeft - MarginRight;
        public double ContentHeight => (Landscape ? PaperWidth : PaperHeight) - MarginTop - MarginBottom;
    }

    internal enum HTML_EXPORT_THEME { CURRENT_DOCUMENT, LIGHT, DARK }

    internal sealed record DocumentExportRequest(string Destination, PdfExportOptions? Pdf, HTML_EXPORT_THEME HtmlTheme,
        bool KeepCodeHighlight, bool Overwrite);

    public partial class DocumentExportWindow : Window
    {
        private bool IsPdf => _pdfFormatBtn.IsChecked == true;
        private string Extension => IsPdf ? ".pdf" : ".html";
        internal DocumentExportRequest? Request { get; private set; }

        public DocumentExportWindow()
        {
            InitializeComponent();
        }

        internal DocumentExportWindow(string documentPath, DOCUMENT_STYLE style, bool pageNumbersSupported, bool keepCodeHighlight) : this()
        {
            _styleDrop.SelectedIndex = (int)style;
            _highlightCheck.IsChecked = keepCodeHighlight;
            _pageNumbersCheck.IsChecked = pageNumbersSupported;
            _pageNumbersCheck.IsEnabled = pageNumbersSupported;
            if (!pageNumbersSupported)
            {
                _pageNumbersCheck.Content = AppText.Get("UiPageNumbersUnavailable");
            }
            _pdfFormatBtn.IsChecked = true;
            _fileNameInput.Text = Path.GetFileNameWithoutExtension(documentPath) + ".pdf";
            _folderInput.Text = Path.GetDirectoryName(documentPath) ?? string.Empty;
        }

        private void OnFormatChangedActioned(object sender, RoutedEventArgs eventArgs)
        {
            _pdfOptionsPanel.IsVisible = IsPdf;
            _htmlThemePanel.IsVisible = _htmlFormatBtn.IsChecked == true;
            _fileNameInput.Text = ApplyFileExtension(_fileNameInput.Text ?? string.Empty, keepHtm: false);
            _validationTxt.IsVisible = false;
        }

        private void OnCancelActioned(object sender, RoutedEventArgs eventArgs) => Close(false);

        private async void OnBrowseFolderActioned(object sender, RoutedEventArgs eventArgs)
        {
            var picker = new FolderPickerOpenOptions { Title = AppText.Get("UiChooseSaveFolder") };
            string? folder = _folderInput.Text?.Trim();
            if (Directory.Exists(folder))
            {
                picker.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(folder);
            }
            var folders = await StorageProvider.OpenFolderPickerAsync(picker);
            if (folders.FirstOrDefault()?.TryGetLocalPath() is { } selected)
            {
                _folderInput.Text = selected;
                _validationTxt.IsVisible = false;
            }
        }

        private async void OnConfirmActioned(object sender, RoutedEventArgs eventArgs)
        {
            string name = _fileNameInput.Text?.Trim() ?? string.Empty;
            string folder = _folderInput.Text?.Trim() ?? string.Empty;
            if (name.Length == 0 || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                ShowValidation(AppText.Get("UiInvalidFileName"));
                _fileNameInput.Focus();
                return;
            }

            if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            {
                ShowValidation(AppText.Get("UiSelectExistingSaveFolder"));
                _folderInput.Focus();
                return;
            }

            PdfExportOptions? pdf = IsPdf ? ReadPdfOptions() : null;
            if (IsPdf && pdf is null)
            {
                _pdfOptionsPanel.IsExpanded = true;
                return;
            }

            string destination;
            try
            {
                destination = Path.GetFullPath(Path.Combine(folder, ApplyFileExtension(name, keepHtm: true)));
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
            {
                ShowValidation(AppText.Get("UiCheckSavePath"));
                return;
            }

            if (Directory.Exists(destination))
            {
                ShowValidation(AppText.Get("UiSameNamedFolder"));
                return;
            }

            bool overwrite = File.Exists(destination);
            if (overwrite && !await ConfirmOverwrite_async(destination))
            {
                return;
            }

            HTML_EXPORT_THEME htmlTheme = _htmlThemeDrop.SelectedIndex switch
            {
                1 => HTML_EXPORT_THEME.LIGHT,
                2 => HTML_EXPORT_THEME.DARK,
                _ => HTML_EXPORT_THEME.CURRENT_DOCUMENT
            };
            Request = new DocumentExportRequest(destination, pdf, htmlTheme, _highlightCheck.IsChecked == true, overwrite);
            Close(true);
        }

        private async Task<bool> ConfirmOverwrite_async(string destination)
        {
            var dialog = new Window
            {
                Title = AppText.Get("UiOverwriteTitle"),
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                RequestedThemeVariant = ActualThemeVariant,
                ShowInTaskbar = false,
                CanResize = false
            };
            var cancel = new Button { Content = AppText.Get("UiCancel"), IsCancel = true };
            var save = new Button { Content = AppText.Get("UiSave"), IsDefault = true };
            cancel.Click += (_, _) => dialog.Close(false);
            save.Click += (_, _) => dialog.Close(true);
            var buttons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, Children = { cancel, save } };
            dialog.Content = new StackPanel { Margin = new Thickness(20), Spacing = 16, Children =
                { new TextBlock { Text = AppText.Format("UiOverwritePrompt", Path.GetFileName(destination)),
                    MaxWidth = 420, TextWrapping = TextWrapping.Wrap }, buttons } };
            return await dialog.ShowDialog<bool>(this);
        }

        private string ApplyFileExtension(string name, bool keepHtm)
        {
            string current = Path.GetExtension(name);
            if (name.Length == 0 || current.Equals(Extension, StringComparison.OrdinalIgnoreCase)
                || (keepHtm && !IsPdf && current.Equals(".htm", StringComparison.OrdinalIgnoreCase)))
            {
                return name;
            }

            if (current.Equals(".pdf", StringComparison.OrdinalIgnoreCase) || current.Equals(".html", StringComparison.OrdinalIgnoreCase)
                || current.Equals(".htm", StringComparison.OrdinalIgnoreCase))
            {
                return Path.ChangeExtension(name, Extension);
            }
            return name + Extension;
        }

        private PdfExportOptions? ReadPdfOptions()
        {
            if (!TryReadMargin(_topInput.Text, out double top) || !TryReadMargin(_rightInput.Text, out double right)
                || !TryReadMargin(_bottomInput.Text, out double bottom) || !TryReadMargin(_leftInput.Text, out double left))
            {
                ShowValidation(AppText.Get("UiInvalidMargin"));
                return null;
            }

            var options = new PdfExportOptions(_paperDrop.SelectedIndex == 1, _orientationDrop.SelectedIndex == 1,
                (DOCUMENT_STYLE)_styleDrop.SelectedIndex, top, right, bottom, left, _pageNumbersCheck.IsChecked == true);
            if (options.ContentWidth < 1 || options.ContentHeight < 1)
            {
                ShowValidation(AppText.Get("UiMarginsTooLarge"));
                return null;
            }
            if (options.PageNumbers && bottom < 8)
            {
                ShowValidation(AppText.Get("UiPageNumberMargin"));
                return null;
            }

            return options;
        }

        private static bool TryReadMargin(string? input, out double margin)
        {
            return double.TryParse(input, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign
                | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.CurrentCulture, out margin)
                && double.IsFinite(margin) && margin >= 0;
        }

        private void ShowValidation(string message)
        {
            _validationTxt.Text = message;
            _validationTxt.IsVisible = true;
        }
    }
}
