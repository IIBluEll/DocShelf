using System.Globalization;
using System.Windows;

namespace DocShelf.Desktop
{
    internal sealed record PdfExportOptions(bool Letter, bool Landscape, DOCUMENT_STYLE Style,
        double MarginTop, double MarginRight, double MarginBottom, double MarginLeft, bool IncludeContents, bool PageNumbers)
    {
        public double PaperWidth => Letter ? 215.9 : 210;
        public double PaperHeight => Letter ? 279.4 : 297;
        public double ContentWidth => (Landscape ? PaperHeight : PaperWidth) - MarginLeft - MarginRight;
        public double ContentHeight => (Landscape ? PaperWidth : PaperHeight) - MarginTop - MarginBottom;
    }

    public partial class PdfExportWindow : Window
    {
        internal PdfExportOptions? Options { get; private set; }

        internal PdfExportWindow(DOCUMENT_STYLE style, bool pageNumbersSupported)
        {
            InitializeComponent();
            _styleDrop.SelectedIndex = (int)style;
            _pageNumbersCheck.IsChecked = pageNumbersSupported;
            _pageNumbersCheck.IsEnabled = pageNumbersSupported;
            if (!pageNumbersSupported)
            {
                _pageNumbersCheck.Content = "페이지 번호 표시 (WebView2 131 이상 필요)";
            }
        }

        private void OnConfirmActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (!TryReadMargin(_topInput.Text, out double top) || !TryReadMargin(_rightInput.Text, out double right)
                || !TryReadMargin(_bottomInput.Text, out double bottom) || !TryReadMargin(_leftInput.Text, out double left))
            {
                ShowValidation("여백은 0 이상의 숫자로 입력하세요.");
                return;
            }

            var options = new PdfExportOptions(_paperDrop.SelectedIndex == 1, _orientationDrop.SelectedIndex == 1,
                (DOCUMENT_STYLE)_styleDrop.SelectedIndex, top, right, bottom, left, _contentsCheck.IsChecked == true, _pageNumbersCheck.IsChecked == true);
            if (options.ContentWidth < 1 || options.ContentHeight < 1)
            {
                ShowValidation("선택한 용지에 본문이 들어갈 수 있도록 여백을 줄이세요.");
                return;
            }
            if (options.PageNumbers && bottom < 8)
            {
                ShowValidation("페이지 번호를 표시하려면 아래쪽 여백이 8mm 이상이어야 합니다.");
                return;
            }

            Options = options;
            DialogResult = true;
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
