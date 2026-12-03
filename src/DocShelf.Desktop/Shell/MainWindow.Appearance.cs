using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private readonly ReaderSettingsStore READER_SETTINGS_STORE = new();
        private ReaderSettings _readerSettings = new();
        private ReaderSettings _appearanceSettings = new();
        private ReaderSettingsView? _settingsView;
        private bool _darkAppearance;

        private void InitializeReaderSettings()
        {
            try
            {
                _readerSettings = READER_SETTINGS_STORE.Load();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                Trace.TraceWarning(AppText.Get("UiLoadSettingsLog"), exception.Message);
            }

            _appearanceSettings = _readerSettings;
            AppText.Apply(_readerSettings.Language);
            Language = XmlLanguage.GetLanguage(AppText.LanguageCode);
            _darkAppearance = ReaderPalette.IsDark(_readerSettings.Theme);
            ReaderPalette.Apply(_darkAppearance, _readerSettings.Accent);
        }

        private void OnOpenReaderSettingsActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_settingsView is { } existing)
            {
                existing.FocusCategory();
                return;
            }

            var view = new ReaderSettingsView(_readerSettings);
            view.AppearanceChanged += PreviewReaderSettings;
            view.SaveRequested += SaveReaderSettings;
            view.CancelRequested += CloseSettingsOrSupport;
            view.AddWorkspaceRequested += ChooseWorkspaceFolder_async;
            view.RenameWorkspaceRequested += RenameWorkspace_async;
            view.RemoveWorkspaceRequested += RemoveWorkspace_async;
            view.EditExclusionsRequested += EditWorkspaceExclusions_async;
            _showSupportPage = false;
            _settingsView = view;
            _settingsHost.Content = view;
            UpdateWorkspaceButtons();
            UpdateDocumentControls();
            UpdateDocumentLibraryControls();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (!_isClosed && _settingsView == view)
                {
                    view.FocusCategory();
                }
            }));
        }

        private async void SaveReaderSettings(ReaderSettings settings)
        {
            try
            {
                READER_SETTINGS_STORE.Save(settings);
                bool languageChanged = SetReaderSettings(settings);
                CloseSettingsOrSupport();
                if (languageChanged && _activeDocumentTab is not null)
                {
                    await RefreshDocument_async();
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _settingsView?.ShowSaveError(AppText.Format("UiSaveSettingsError", exception.Message));
            }
        }

        private bool DismissReaderSettings()
        {
            if (_settingsView is not { } view)
            {
                return false;
            }

            view.AppearanceChanged -= PreviewReaderSettings;
            view.SaveRequested -= SaveReaderSettings;
            view.CancelRequested -= CloseSettingsOrSupport;
            view.AddWorkspaceRequested -= ChooseWorkspaceFolder_async;
            view.RenameWorkspaceRequested -= RenameWorkspace_async;
            view.RemoveWorkspaceRequested -= RemoveWorkspace_async;
            view.EditExclusionsRequested -= EditWorkspaceExclusions_async;
            _settingsView = null;
            _settingsHost.Content = null;
            _ = ApplyReaderAppearance_async(_readerSettings, updatePreview: false);
            return true;
        }

        private void CloseSettingsOrSupport()
        {
            bool supportWasOpen = _showSupportPage;
            bool focusWasInPage = supportWasOpen ? _supportPage.IsKeyboardFocusWithin : _settingsView?.IsKeyboardFocusWithin == true;
            if (DismissSettingsOrSupport())
            {
                UpdateDocumentControls();
                UpdateDocumentLibraryControls();
                if (focusWasInPage)
                {
                    (supportWasOpen ? _supportNavBtn : _settingsNavBtn).Focus();
                }
                if (_readyPage is { } page)
                {
                    _ = ApplyPreviewAppearance_async(page);
                }
            }
        }

        private bool SetReaderSettings(ReaderSettings settings)
        {
            ReaderSettings previous = _readerSettings;
            _readerSettings = settings;
            bool languageChanged = AppText.Apply(settings.Language);
            if (languageChanged)
            {
                Language = XmlLanguage.GetLanguage(AppText.LanguageCode);
                RefreshHomeWorkspaces();
                ResetWorkspaceSearchResults();
                _favoriteDocumentsList.Items.Refresh();
            }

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
            return languageChanged;
        }

        private async void PreviewReaderSettings(ReaderSettings settings)
        {
            await ApplyReaderAppearance_async(settings, updatePreview: false);
        }

        private void OnSystemPreferenceChangedActioned(object sender, UserPreferenceChangedEventArgs eventArgs)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
            {
                if (!_isClosed && _appearanceSettings.Theme == APP_THEME.SYSTEM)
                {
                    _settingsView?.UpdateSample(_appearanceSettings);
                    await ApplyReaderAppearance_async(_appearanceSettings, updatePreview: !IsSettingsOrSupportOpen);
                }
            }));
        }

        private async Task ApplyReaderAppearance_async(ReaderSettings settings, bool updatePreview = true)
        {
            bool accentChanged = _appearanceSettings.Accent != settings.Accent;
            _appearanceSettings = settings;
            bool dark = ReaderPalette.IsDark(settings.Theme);
            if (_darkAppearance != dark || accentChanged)
            {
                _darkAppearance = dark;
                ReaderPalette.Apply(dark, settings.Accent);
            }

            _documentWebView.DefaultBackgroundColor = dark ? System.Drawing.Color.FromArgb(20, 21, 30) : System.Drawing.Color.White;
            if (updatePreview && _readyPage is { } page)
            {
                await ApplyPreviewAppearance_async(page);
            }
        }

        private DocumentAppearance GetDocumentAppearance()
        {
            if (_settingsView is not null)
            {
                return DocumentAppearance.From(_readerSettings, ReaderPalette.IsDark(_readerSettings.Theme));
            }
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
                    SetDocumentStatus(AppText.Get("UiApplyDocumentStyleError"));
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
                SetDocumentStatus(AppText.Get("UiCodeCopied"));
            }
            catch (ExternalException)
            {
                SetDocumentStatus(AppText.Get("UiClipboardUnavailable"));
            }
        }

        private void SetDocumentStatus(string message)
        {
            _documentStatusTxt.Tag = null;
            _documentStatusTxt.Text = message;
        }

        private void UpdateDocumentStatus()
        {
            bool watching = _watcher is not null && _readerSettings.AutoRefresh;
            _watchIndicator.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, watching ? "ReaderSuccess" : "ReaderMuted");
            if (_readyPage is not null)
            {
                string status = watching ? AppText.Get("UiWatchingDocument") : _readerSettings.AutoRefresh
                    ? AppText.Get("UiCannotWatchDocument") : AppText.Get("UiAutoRefreshOff");
                SetDocumentStatus(status);
            }
            UpdateDocumentInfo();
        }

        private void UpdateDocumentInfo()
        {
            _documentInfoTxt.Text = _readyPage is { } page
                ? $"{page.EncodingName}  ·  {(page.IsPlainText ? "TXT" : "Markdown")}  ·  {_documentWebView.ZoomFactor:P0}" : string.Empty;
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
                SetDocumentStatus(AppText.Get("UiRevealDocumentError"));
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
                button.SetResourceReference(AutomationProperties.NameProperty, maximized ? "UiRestoreWindow" : "UiMaximize");
            }
        }

        private void OnCloseWindowActioned(object sender, RoutedEventArgs eventArgs)
        {
            SystemCommands.CloseWindow(this);
        }
    }
}
