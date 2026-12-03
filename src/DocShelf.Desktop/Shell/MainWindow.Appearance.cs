using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const string EMPTY_DOCUMENT_STATUS = "파일을 열거나 Workspace 폴더를 등록하세요.";
        private readonly ReaderSettingsStore READER_SETTINGS_STORE = new();
        private ReaderSettings _readerSettings = new();
        private ReaderSettings _appearanceSettings = new();
        private bool _darkAppearance;

        private void InitializeReaderSettings()
        {
            try
            {
                _readerSettings = READER_SETTINGS_STORE.Load();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                Trace.TraceWarning("DocShelf 환경 설정을 읽을 수 없습니다. {0}", exception.Message);
            }

            _appearanceSettings = _readerSettings;
            _darkAppearance = ReaderPalette.IsDark(_readerSettings.Theme);
            ReaderPalette.Apply(_darkAppearance);
        }

        private async void OnOpenReaderSettingsActioned(object sender, RoutedEventArgs eventArgs)
        {
            var dialog = new ReaderSettingsWindow(_readerSettings)
            {
                Owner = this,
                Width = Math.Clamp(ActualWidth - 80, 580, 960),
                Height = Math.Clamp(ActualHeight - 42, 440, 700)
            };
            dialog.AppearanceChanged += PreviewReaderSettings;
            bool save = dialog.ShowDialog() == true;
            dialog.AppearanceChanged -= PreviewReaderSettings;
            if (_isClosed)
            {
                return;
            }

            if (save)
            {
                try
                {
                    READER_SETTINGS_STORE.Save(dialog.SelectedSettings);
                    SetReaderSettings(dialog.SelectedSettings);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _documentStatusTxt.Text = $"환경 설정을 저장할 수 없습니다. {exception.Message}";
                }
            }

            await ApplyReaderAppearance_async(_readerSettings);
        }

        private void SetReaderSettings(ReaderSettings settings)
        {
            ReaderSettings previous = _readerSettings;
            _readerSettings = settings;
            if (previous.ShowToc != settings.ShowToc)
            {
                _showTocSidebar = settings.ShowToc;
                UpdateTocVisibility();
            }

            if (previous.AutoRefresh != settings.AutoRefresh && CurrentDocumentPath is { } path)
            {
                RELOAD_TIMER.Stop();
                StartWatching(path);
                UpdateDocumentStatus();
            }
        }

        private async void PreviewReaderSettings(ReaderSettings settings)
        {
            await ApplyReaderAppearance_async(settings);
        }

        private void OnSystemPreferenceChangedActioned(object sender, UserPreferenceChangedEventArgs eventArgs)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
            {
                if (!_isClosed && _appearanceSettings.Theme == APP_THEME.SYSTEM)
                {
                    await ApplyReaderAppearance_async(_appearanceSettings);
                }
            }));
        }

        private async Task ApplyReaderAppearance_async(ReaderSettings settings)
        {
            _appearanceSettings = settings;
            bool dark = ReaderPalette.IsDark(settings.Theme);
            if (_darkAppearance != dark)
            {
                _darkAppearance = dark;
                ReaderPalette.Apply(dark);
            }

            _documentWebView.DefaultBackgroundColor = dark ? System.Drawing.Color.FromArgb(23, 27, 34) : System.Drawing.Color.White;
            if (_readyPage is { } page)
            {
                await ApplyPreviewAppearance_async(page);
            }
        }

        private DocumentAppearance GetDocumentAppearance()
        {
            return DocumentAppearance.From(_appearanceSettings, _darkAppearance);
        }

        private async Task ApplyPreviewAppearance_async(PreviewPage page)
        {
            try
            {
                await PREVIEW.ApplyAppearance_async(page, GetDocumentAppearance());
            }
            catch (Exception exception) when (exception is InvalidOperationException or COMException)
            {
                if (!_isClosed && page == _readyPage)
                {
                    _documentStatusTxt.Text = "본문 스타일을 표시할 수 없습니다.";
                }
            }
        }

        private void OnCopyCodeActioned(PreviewPage page, string code)
        {
            if (_isClosed || page != _readyPage)
            {
                return;
            }

            try
            {
                Clipboard.SetText(code);
                _documentStatusTxt.Text = "코드를 복사했습니다.";
            }
            catch (ExternalException)
            {
                _documentStatusTxt.Text = "클립보드를 사용할 수 없습니다.";
            }
        }

        private void UpdateDocumentStatus()
        {
            bool watching = _watcher is not null && _readerSettings.AutoRefresh;
            _watchIndicator.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, watching ? "ReaderSuccess" : "ReaderMuted");
            if (_readyPage is not null)
            {
                string status = watching ? "파일 변경 감지 활성화" : _readerSettings.AutoRefresh
                    ? "파일 변경을 감지할 수 없습니다." : "자동 갱신 꺼짐";
                _documentStatusTxt.Text = status;
            }
            UpdateDocumentInfo();
        }

        private void UpdateDocumentInfo()
        {
            _documentInfoTxt.Text = _readyPage is { } page ? $"{page.EncodingName}  ·  Markdown  ·  {_documentWebView.ZoomFactor:P0}" : string.Empty;
        }

        private void OnLibrarySectionChangedActioned(object sender, RoutedEventArgs eventArgs)
        {
            _recentLibraryPanel.Visibility = _recentDocumentsNav.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            _favoriteLibraryPanel.Visibility = _favoriteDocumentsNav.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void OnToggleSourceViewActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_activeDocumentTab is { } tab)
            {
                await ChangeReadingMode_async(tab, tab.Mode == READING_MODE.SOURCE ? READING_MODE.READING : READING_MODE.SOURCE);
            }
        }

        private void OnRevealDocumentActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (CurrentDocumentPath is not { } path)
            {
                return;
            }

            try
            {
                var startInfo = new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false };
                Process.Start(startInfo)?.Dispose();
            }
            catch (Win32Exception)
            {
                _documentStatusTxt.Text = "탐색기에서 문서를 표시할 수 없습니다.";
            }
        }

        private void OnMinimizeWindowActioned(object sender, RoutedEventArgs eventArgs)
        {
            SystemCommands.MinimizeWindow(this);
        }

        private void OnMaximizeWindowActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (WindowState == WindowState.Maximized)
            {
                SystemCommands.RestoreWindow(this);
            }
            else
            {
                SystemCommands.MaximizeWindow(this);
            }
        }

        protected override void OnStateChanged(EventArgs eventArgs)
        {
            base.OnStateChanged(eventArgs);
            if (_maximizeWindowBtn is { } button)
            {
                bool maximized = WindowState == WindowState.Maximized;
                button.Content = maximized ? "❐" : "□";
                AutomationProperties.SetName(button, maximized ? "이전 크기로 복원" : "최대화");
            }
        }

        private void OnCloseWindowActioned(object sender, RoutedEventArgs eventArgs)
        {
            SystemCommands.CloseWindow(this);
        }
    }
}
