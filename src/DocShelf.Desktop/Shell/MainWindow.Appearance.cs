using Avalonia.Input.Platform;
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
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private readonly ReaderSettingsStore READER_SETTINGS_STORE = new();
        private ReaderSettings _readerSettings = new();
        private ReaderSettings _appearanceSettings = new();
        private ReaderSettingsView? _settingsView;
        private bool _darkAppearance;
        private double _previewZoom = 1;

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
            Dispatcher.UIThread.Post(() =>
            {
                if (!_isClosed && _settingsView == view)
                {
                    view.FocusCategory();
                }
            }, DispatcherPriority.Loaded);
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
                _ = ApplyPinnedPreviewAppearance_async();
            }
        }

        private bool SetReaderSettings(ReaderSettings settings)
        {
            ReaderSettings previous = _readerSettings;
            _readerSettings = settings;
            bool languageChanged = AppText.Apply(settings.Language);
            if (languageChanged)
            {
                RefreshHomeWorkspaces();
                ResetWorkspaceSearchResults();
                UpdateHomeDocumentLists();
                UpdateDocumentUpdateNotice();
                UpdateOpenReviewText();
            }

            if (previous.ShowToc != settings.ShowToc)
            {
                _showTocSidebar = settings.ShowToc;
                UpdateTocVisibility();
            }

            if (previous.ShowFoldersWithoutDocuments != settings.ShowFoldersWithoutDocuments)
            {
                RefreshWorkspaceSnapshots(refreshExisting: true);
            }

            if (previous.AutoRefresh != settings.AutoRefresh)
            {
                RELOAD_TIMER.Stop();
                DOCUMENT_UPDATE_TIMER.Stop();
                PENDING_DOCUMENT_UPDATES.Clear();
                WORKSPACE_STRUCTURE_CHANGES.Clear();
                _checkMissingDocuments = false;
                if (!settings.AutoRefresh)
                {
                    HideDocumentUpdateNotice();
                }
                SynchronizeDocumentUpdateWatchers();
                if (CurrentDocumentPath is { } path)
                {
                    StartWatching(path);
                    UpdateDocumentStatus();
                }
            }
            return languageChanged;
        }

        private async void PreviewReaderSettings(ReaderSettings settings)
        {
            await ApplyReaderAppearance_async(settings, updatePreview: false);
        }

        private void OnSystemPreferenceChangedActioned(object? sender, EventArgs eventArgs)
        {
            Dispatcher.UIThread.Post(async () =>
            {
                if (!_isClosed && _appearanceSettings.Theme == APP_THEME.SYSTEM)
                {
                    _settingsView?.UpdateSample(_appearanceSettings);
                    await ApplyReaderAppearance_async(_appearanceSettings, updatePreview: !IsSettingsOrSupportOpen);
                }
            }, DispatcherPriority.Background);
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

            RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
            if (updatePreview && _readyPage is { } page)
            {
                await ApplyPreviewAppearance_async(page);
                await ApplyPinnedPreviewAppearance_async();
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

        private async void OnCopyCodeActioned(PreviewPage page, string code)
        {
            if (_isClosed || (page != _readyPage && page != _pinnedPreviewPage))
            {
                return;
            }

            try
            {
                await Clipboard!.SetTextAsync(code);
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
            UpdateStatusBarVisibility();
        }

        private void UpdateStatusBarVisibility()
        {
            _statusBar.IsVisible = !(_welcomePanel.IsVisible && Equals(_documentStatusTxt.Tag, "Empty"));
        }

        private void UpdateDocumentStatus()
        {
            bool watching = _watcher is not null && _readerSettings.AutoRefresh;
            _watchIndicator.SetResourceReference(Avalonia.Controls.Shapes.Shape.FillProperty, watching ? "ReaderSuccess" : "ReaderMuted");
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
                ? $"{page.EncodingName}  ·  {(page.IsPlainText ? "TXT" : "Markdown")}  ·  {_previewZoom:P0}" : string.Empty;
        }

        private void OnRevealDocumentActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (CurrentDocumentPath is not { } path)
            {
                return;
            }

            try
            {
                var startInfo = new ProcessStartInfo { UseShellExecute = false };
                if (OperatingSystem.IsMacOS())
                {
                    startInfo.FileName = "open";
                    startInfo.ArgumentList.Add("-R");
                    startInfo.ArgumentList.Add(path);
                }
                else if (OperatingSystem.IsWindows())
                {
                    startInfo.FileName = "explorer.exe";
                    startInfo.ArgumentList.Add("/select," + path);
                }
                else
                {
                    startInfo.FileName = "xdg-open";
                    startInfo.ArgumentList.Add(Path.GetDirectoryName(path)!);
                }
                Process.Start(startInfo)?.Dispose();
            }
            catch (Win32Exception)
            {
                SetDocumentStatus(AppText.Get("UiRevealDocumentError"));
            }
        }

        private void OnTitleBarPointerPressedActioned(object? sender, PointerPressedEventArgs eventArgs)
        {
            if (!eventArgs.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            if (eventArgs.ClickCount == 2)
            {
                ToggleMaximized();
            }
            else
            {
                BeginMoveDrag(eventArgs);
            }
            eventArgs.Handled = true;
        }

        private void OnMinimizeWindowActioned(object? sender, RoutedEventArgs eventArgs) => WindowState = WindowState.Minimized;

        private void OnMaximizeWindowActioned(object? sender, RoutedEventArgs eventArgs) => ToggleMaximized();

        private void OnCloseWindowActioned(object? sender, RoutedEventArgs eventArgs) => Close();

        private void ToggleMaximized() =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        private void UpdateMaximizeButton()
        {
            bool maximized = WindowState == WindowState.Maximized;
            string label = maximized ? "UiRestoreWindow" : "UiMaximize";
            _maximizeWindowIcon.SetResourceReference(Avalonia.Controls.Shapes.Path.DataProperty,
                maximized ? "ReaderIconRestoreWindow" : "ReaderIconMaximizeWindow");
            _maximizeWindowBtn.SetResourceReference(Avalonia.Automation.AutomationProperties.NameProperty, label);
            _maximizeWindowBtn.SetResourceReference(ToolTip.TipProperty, label);
        }

    }
}
