using System;
using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Win32;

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

    internal sealed record DocumentExportRequest(string Destination, PdfExportOptions? Pdf, bool KeepCodeHighlight, bool Overwrite);

    public partial class DocumentExportWindow : Window
    {
        private bool IsPdf => _pdfFormatBtn.IsChecked == true;
        private string Extension => IsPdf ? ".pdf" : ".html";
        internal DocumentExportRequest? Request { get; private set; }

        internal DocumentExportWindow(string documentPath, DOCUMENT_STYLE style, bool pageNumbersSupported, bool keepCodeHighlight)
        {
            InitializeComponent();
            MaxHeight = SystemParameters.WorkArea.Height;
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
            _pdfOptionsPanel.Visibility = IsPdf ? Visibility.Visible : Visibility.Collapsed;
            _fileNameInput.Text = ApplyFileExtension(_fileNameInput.Text, keepHtm: false);
            _validationTxt.Visibility = Visibility.Collapsed;
        }

        private void OnBrowseFolderActioned(object sender, RoutedEventArgs eventArgs)
        {
            var picker = new OpenFolderDialog { Title = AppText.Get("UiChooseSaveFolder") };
            string folder = _folderInput.Text.Trim();
            if (Directory.Exists(folder))
            {
                picker.InitialDirectory = folder;
            }
            if (picker.ShowDialog(this) == true)
            {
                _folderInput.Text = picker.FolderName;
                _validationTxt.Visibility = Visibility.Collapsed;
            }
        }

        private void OnConfirmActioned(object sender, RoutedEventArgs eventArgs)
        {
            string name = _fileNameInput.Text.Trim();
            string folder = _folderInput.Text.Trim();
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
            if (overwrite && MessageBox.Show(this, AppText.Format("UiOverwritePrompt", Path.GetFileName(destination)),
                    AppText.Get("UiOverwriteTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                return;
            }

            Request = new DocumentExportRequest(destination, pdf, _highlightCheck.IsChecked == true, overwrite);
            DialogResult = true;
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

        private static bool TryReadMargin(string input, out double margin)
        {
            return double.TryParse(input, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign
                | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.CurrentCulture, out margin)
                && double.IsFinite(margin) && margin >= 0;
        }

        private void ShowValidation(string message)
        {
            _validationTxt.Text = message;
            _validationTxt.Visibility = Visibility.Visible;
        }
    }
}
