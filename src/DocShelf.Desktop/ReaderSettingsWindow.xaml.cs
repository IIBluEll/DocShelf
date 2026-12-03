using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DocShelf.Desktop
{
    public partial class ReaderSettingsWindow : Window
    {
        private bool _updatingControls;

        internal ReaderSettingsWindow(ReaderSettings settings)
        {
            InitializeComponent();
            foreach (ComboBox comboBox in new[] { _themeDrop, _styleDrop, _fontDrop, _codeThemeDrop })
            {
                comboBox.SelectionChanged += (_, _) => OnDraftChanged();
            }
            foreach (Slider slider in new[] { _fontSizeSlider, _lineHeightSlider, _contentWidthSlider })
            {
                slider.ValueChanged += (_, _) => OnDraftChanged();
            }
            _lineNumbersCheck.Checked += (_, _) => OnDraftChanged();
            _lineNumbersCheck.Unchecked += (_, _) => OnDraftChanged();
            Populate(settings);
        }

        internal event Action<ReaderSettings>? AppearanceChanged;
        internal ReaderSettings SelectedSettings { get; private set; } = new();

        private void Populate(ReaderSettings settings)
        {
            _updatingControls = true;
            _themeDrop.SelectedIndex = (int)settings.Theme;
            _styleDrop.SelectedIndex = (int)settings.Style;
            _fontDrop.SelectedIndex = (int)settings.Font;
            _codeThemeDrop.SelectedIndex = (int)settings.CodeTheme;
            _fontSizeSlider.Value = settings.FontSize;
            _lineHeightSlider.Value = settings.LineHeight;
            _contentWidthSlider.Value = settings.ContentWidth;
            _lineNumbersCheck.IsChecked = settings.LineNumbers;
            _tocCheck.IsChecked = settings.ShowToc;
            _autoRefreshCheck.IsChecked = settings.AutoRefresh;
            _restoreSessionCheck.IsChecked = settings.RestoreSession;
            _updatingControls = false;
            OnDraftChanged();
        }

        private ReaderSettings ReadDraft()
        {
            return new ReaderSettings
            {
                Theme = (APP_THEME)_themeDrop.SelectedIndex,
                Style = (DOCUMENT_STYLE)_styleDrop.SelectedIndex,
                Font = (READER_FONT)_fontDrop.SelectedIndex,
                CodeTheme = (CODE_THEME)_codeThemeDrop.SelectedIndex,
                FontSize = (int)Math.Round(_fontSizeSlider.Value),
                LineHeight = Math.Round(_lineHeightSlider.Value, 1),
                ContentWidth = (int)Math.Round(_contentWidthSlider.Value),
                LineNumbers = _lineNumbersCheck.IsChecked == true,
                ShowToc = _tocCheck.IsChecked == true,
                AutoRefresh = _autoRefreshCheck.IsChecked == true,
                RestoreSession = _restoreSessionCheck.IsChecked == true
            }.Normalize();
        }

        private void OnDraftChanged()
        {
            if (_updatingControls)
            {
                return;
            }

            ReaderSettings settings = ReadDraft();
            _fontSizeTxt.Text = $"{settings.FontSize}px";
            _lineHeightTxt.Text = $"{settings.LineHeight:0.0}";
            _contentWidthTxt.Text = $"{settings.ContentWidth}px";
            UpdateSample(settings);
            AppearanceChanged?.Invoke(settings);
        }

        private void UpdateSample(ReaderSettings settings)
        {
            DocumentAppearance appearance = DocumentAppearance.From(settings, ReaderPalette.IsDark(settings.Theme));
            bool documentDark = appearance.Palette == "dark";
            bool paper = appearance.Palette == "paper";
            bool codeDark = appearance.CodePalette == "dark";
            _samplePanel.Background = SampleBrush(documentDark ? 0x171B22 : paper ? 0xFCFAF4 : 0xFDFDFE);
            _sampleHeadingTxt.Foreground = _sampleBodyTxt.Foreground = SampleBrush(documentDark ? 0xE5EAF2 : paper ? 0x403831 : 0x2E3B50);
            _sampleBodyTxt.FontSize = settings.FontSize;
            _sampleBodyTxt.LineHeight = settings.FontSize * settings.LineHeight;
            _sampleBodyTxt.MaxWidth = settings.ContentWidth * 0.6;
            _sampleBodyTxt.HorizontalAlignment = HorizontalAlignment.Left;
            _sampleBodyTxt.FontFamily = settings.Font switch
            {
                READER_FONT.SANS_SERIF => new FontFamily("Malgun Gothic"),
                READER_FONT.SERIF => new FontFamily("Georgia, Batang"),
                _ => new FontFamily("Segoe UI, Malgun Gothic")
            };
            _sampleCodePanel.Background = SampleBrush(codeDark ? 0x242C38 : 0xEDF1F7);
            _sampleCodeTxt.Foreground = SampleBrush(codeDark ? 0xA4CDFF : 0x2E507F);
            _sampleCodeTxt.Text = settings.LineNumbers ? "1   public void OpenDocument()" : "public void OpenDocument()";
        }

        private static SolidColorBrush SampleBrush(int color)
        {
            return new SolidColorBrush(Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color));
        }

        private void OnRestoreDefaultsActioned(object sender, RoutedEventArgs eventArgs)
        {
            Populate(new ReaderSettings());
        }

        private void OnSaveActioned(object sender, RoutedEventArgs eventArgs)
        {
            SelectedSettings = ReadDraft();
            DialogResult = true;
        }

        private void OnCancelActioned(object sender, RoutedEventArgs eventArgs)
        {
            DialogResult = false;
        }
    }
}
