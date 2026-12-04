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
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    public partial class ReaderSettingsView : UserControl
    {
        private readonly RadioButton[] THEME_CHOICES;
        private readonly RadioButton[] ACCENT_CHOICES;
        private bool _updatingControls;
        private bool _workspaceBusy;

        public ReaderSettingsView() : this(new ReaderSettings())
        {
        }

        internal ReaderSettingsView(ReaderSettings settings)
        {
            InitializeComponent();
            THEME_CHOICES = new[] { _systemThemeBtn, _lightThemeBtn, _darkThemeBtn };
            ACCENT_CHOICES = new[] { _purpleAccentBtn, _blueAccentBtn, _skyAccentBtn, _mintAccentBtn,
                _oliveAccentBtn, _orangeAccentBtn, _pinkAccentBtn, _lilacAccentBtn };
            foreach (RadioButton choice in THEME_CHOICES)
            {
                choice.IsCheckedChanged += (_, _) => OnDraftChanged();
            }
            foreach (RadioButton choice in ACCENT_CHOICES)
            {
                choice.IsCheckedChanged += (_, _) => OnDraftChanged();
            }
            foreach (ComboBox comboBox in new[] { _styleDrop, _fontDrop, _codeThemeDrop, _codeFontDrop })
            {
                comboBox.SelectionChanged += (_, _) => OnDraftChanged();
            }
            foreach (Slider slider in new[] { _fontSizeSlider, _lineHeightSlider, _contentWidthSlider })
            {
                slider.ValueChanged += (_, _) => OnDraftChanged();
            }
            _lineNumbersCheck.IsCheckedChanged += (_, _) => OnDraftChanged();
            _versionTxt.Text = AppText.Format("UiVersion", typeof(ReaderSettingsView).Assembly.GetName().Version?.ToString(3));
            Populate(settings);
        }

        internal event Action<ReaderSettings>? AppearanceChanged;
        internal event Action<ReaderSettings>? SaveRequested;
        internal event Action? CancelRequested;
        internal event Func<Task>? AddWorkspaceRequested;
        internal event Func<string, Task>? RenameWorkspaceRequested;
        internal event Func<string, Task>? RemoveWorkspaceRequested;
        internal event Func<Task>? EditExclusionsRequested;

        internal void FocusCategory()
        {
            (_categoryTabs.SelectedItem as TabItem)?.Focus();
        }

        internal void ShowSaveError(string message)
        {
            _saveErrorTxt.Text = message;
            _saveErrorTxt.IsVisible = true;
        }

        internal void SetWorkspaces(IReadOnlyList<RegisteredWorkspace> workspaces, bool workspaceBusy)
        {
            _workspaceBusy = workspaceBusy;
            if (!ReferenceEquals(_workspaceList.ItemsSource, workspaces))
            {
                string? selectedPath = _workspaceList.SelectedValue as string;
                _workspaceList.ItemsSource = workspaces;
                _workspaceList.SelectedValue = selectedPath;
            }

            _workspaceList.IsVisible = !(workspaces.Count == 0);
            _emptyWorkspaceTxt.IsVisible = workspaces.Count == 0;
            UpdateWorkspaceActions();
        }

        private void UpdateWorkspaceActions()
        {
            _addWorkspaceBtn.IsEnabled = !_workspaceBusy;
            bool canManage = !_workspaceBusy && _workspaceList.SelectedItem is RegisteredWorkspace;
            _renameWorkspaceBtn.IsEnabled = canManage;
            _removeWorkspaceBtn.IsEnabled = canManage;
            _excludedFoldersBtn.IsEnabled = !_workspaceBusy;
        }

        private void Populate(ReaderSettings settings)
        {
            _updatingControls = true;
            _languageDrop.SelectedIndex = (int)settings.Language;
            _startupViewDrop.SelectedIndex = (int)settings.StartupView;
            THEME_CHOICES[(int)settings.Theme].IsChecked = true;
            ACCENT_CHOICES[(int)settings.Accent].IsChecked = true;
            _styleDrop.SelectedIndex = (int)settings.Style;
            _fontDrop.SelectedIndex = (int)settings.Font;
            _codeThemeDrop.SelectedIndex = (int)settings.CodeTheme;
            _codeFontDrop.SelectedIndex = (int)settings.CodeFont;
            _fontSizeSlider.Value = settings.FontSize;
            _lineHeightSlider.Value = settings.LineHeight;
            _contentWidthSlider.Value = settings.ContentWidth;
            _lineNumbersCheck.IsChecked = settings.LineNumbers;
            _tocCheck.IsChecked = settings.ShowToc;
            _autoRefreshCheck.IsChecked = settings.AutoRefresh;
            _restoreSessionCheck.IsChecked = settings.RestoreSession;
            _showFoldersWithoutDocumentsCheck.IsChecked = settings.ShowFoldersWithoutDocuments;
            _keepExportHighlightCheck.IsChecked = settings.KeepExportCodeHighlight;
            _updatingControls = false;
            OnDraftChanged();
        }

        private ReaderSettings ReadDraft()
        {
            return new ReaderSettings
            {
                Language = (APP_LANGUAGE)_languageDrop.SelectedIndex,
                StartupView = (STARTUP_VIEW)_startupViewDrop.SelectedIndex,
                Theme = (APP_THEME)Array.FindIndex(THEME_CHOICES, choice => choice.IsChecked == true),
                Accent = (APP_ACCENT)Array.FindIndex(ACCENT_CHOICES, choice => choice.IsChecked == true),
                Style = (DOCUMENT_STYLE)_styleDrop.SelectedIndex,
                Font = (READER_FONT)_fontDrop.SelectedIndex,
                CodeTheme = (CODE_THEME)_codeThemeDrop.SelectedIndex,
                CodeFont = (CODE_FONT)_codeFontDrop.SelectedIndex,
                FontSize = (int)Math.Round(_fontSizeSlider.Value),
                LineHeight = Math.Round(_lineHeightSlider.Value, 1),
                ContentWidth = (int)Math.Round(_contentWidthSlider.Value),
                LineNumbers = _lineNumbersCheck.IsChecked == true,
                ShowToc = _tocCheck.IsChecked == true,
                AutoRefresh = _autoRefreshCheck.IsChecked == true,
                RestoreSession = _restoreSessionCheck.IsChecked == true,
                ShowFoldersWithoutDocuments = _showFoldersWithoutDocumentsCheck.IsChecked == true,
                KeepExportCodeHighlight = _keepExportHighlightCheck.IsChecked == true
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

        internal void UpdateSample(ReaderSettings settings)
        {
            DocumentAppearance appearance = DocumentAppearance.From(settings, ReaderPalette.IsDark(settings.Theme));
            bool documentDark = appearance.Palette == "dark";
            bool paper = appearance.Palette == "paper";
            bool codeDark = appearance.CodePalette == "dark";
            _samplePanel.Background = SampleBrush(documentDark ? 0x14151E : paper ? 0xFCFAF4 : 0xFDFDFE);
            _sampleHeadingTxt.Foreground = _sampleBodyTxt.Foreground = SampleBrush(documentDark ? 0xE6E5F0 : paper ? 0x443C34 : 0x242430);
            _sampleBodyTxt.FontSize = settings.FontSize;
            _sampleBodyTxt.LineHeight = settings.FontSize * settings.LineHeight;
            _sampleBodyTxt.MaxWidth = settings.ContentWidth * 0.6;
            _sampleBodyTxt.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            _sampleBodyTxt.FontFamily = settings.Font switch
            {
                READER_FONT.SANS_SERIF => new FontFamily("Malgun Gothic"),
                READER_FONT.SERIF => new FontFamily("Georgia, Batang"),
                _ => new FontFamily("Segoe UI, Malgun Gothic")
            };
            _sampleCodePanel.Background = SampleBrush(codeDark ? 0x242C38 : 0xEDF1F7);
            _sampleCodeTxt.Foreground = SampleBrush(codeDark ? 0xA4CDFF : 0x2E507F);
            _sampleCodeTxt.FontFamily = new FontFamily(appearance.CodeFontFamily);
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
            _saveErrorTxt.IsVisible = false;
            SaveRequested?.Invoke(ReadDraft());
        }

        private void OnCancelActioned(object sender, RoutedEventArgs eventArgs)
        {
            CancelRequested?.Invoke();
        }

        private void OnWorkspaceSelectionChangedActioned(object sender, SelectionChangedEventArgs eventArgs)
        {
            UpdateWorkspaceActions();
        }

        private void OnCategoryChangedActioned(object sender, SelectionChangedEventArgs eventArgs)
        {
            if (ReferenceEquals(sender, eventArgs.Source) && sender is TabControl tabs
                && (tabs.SelectedItem as TabItem)?.Content is ScrollViewer scrollViewer)
            {
                scrollViewer.Offset = default;
            }
        }

        private async void OnAddWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (AddWorkspaceRequested is { } add)
            {
                await add();
            }
        }

        private async void OnRemoveWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_workspaceList.SelectedItem is RegisteredWorkspace workspace && RemoveWorkspaceRequested is { } remove)
            {
                await remove(workspace.Path);
            }
        }

        private async void OnRenameWorkspaceActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_workspaceList.SelectedItem is RegisteredWorkspace workspace && RenameWorkspaceRequested is { } rename)
            {
                await rename(workspace.Path);
            }
        }

        private async void OnEditExclusionsActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (EditExclusionsRequested is { } edit)
            {
                await edit();
            }
        }
    }
}
