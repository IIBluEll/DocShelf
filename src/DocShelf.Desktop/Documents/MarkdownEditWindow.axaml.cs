using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace DocShelf.Desktop
{
    public partial class MarkdownEditWindow : Window
    {
        private readonly MarkdownEditFile? FILE;
        private readonly string DOCUMENT_PATH = string.Empty;
        private readonly string DOCUMENT_ROOT = string.Empty;
        private bool _isBusy;
        private bool _canClose;
        private bool _canSaveCopy;

        internal bool OriginalChanged { get; private set; }
        internal string? SavedText { get; private set; }
        private string Draft => _markdownInput.Text ?? string.Empty;
        private bool HasEdits => FILE is not null && Draft != FILE.Text;

        public MarkdownEditWindow()
        {
            InitializeComponent();
            AddHandler(KeyDownEvent, OnEditKeyDownActioned, RoutingStrategies.Tunnel);
            Opened += (_, _) => _markdownInput.Focus();
        }

        internal MarkdownEditWindow(string path, string root, MarkdownEditFile file) : this()
        {
            DOCUMENT_PATH = path;
            DOCUMENT_ROOT = root;
            FILE = file;
            _fileNameTxt.Text = Path.GetFileName(path);
            ToolTip.SetTip(_fileNameTxt, path);
            ToolTip.SetTip(_saveEditBtn, OperatingSystem.IsMacOS() ? "⌘S" : "Ctrl+S");
            _markdownInput.NewLine = file.NewLine;
            _markdownInput.Text = file.Text;
            UpdateEditControls();
        }

        protected override void OnClosing(WindowClosingEventArgs eventArgs)
        {
            base.OnClosing(eventArgs);
            if (_canClose)
            {
                return;
            }

            eventArgs.Cancel |= _isBusy || HasEdits;
            if (!_isBusy && HasEdits)
            {
                _discardPanel.IsVisible = true;
                _continueEditingBtn.Focus();
            }
        }

        private async void OnEditKeyDownActioned(object? sender, KeyEventArgs eventArgs)
        {
            KeyModifiers saveModifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
            if (eventArgs.Key == Key.S && eventArgs.KeyModifiers == saveModifier)
            {
                eventArgs.Handled = true;
                await SaveOriginal_async();
            }
            else if (eventArgs.Key == Key.Escape && !_isBusy)
            {
                eventArgs.Handled = true;
                if (_discardPanel.IsVisible)
                {
                    ContinueEditing();
                }
                else
                {
                    Close();
                }
            }
        }

        private void OnMarkdownTextChangedActioned(object? sender, TextChangedEventArgs eventArgs)
        {
            if (FILE is not null)
            {
                UpdateEditControls();
            }
        }

        private void OnCloseEditActioned(object? sender, RoutedEventArgs eventArgs) => Close();
        private void OnContinueEditingActioned(object? sender, RoutedEventArgs eventArgs) => ContinueEditing();

        private void ContinueEditing()
        {
            _discardPanel.IsVisible = false;
            _markdownInput.Focus();
        }

        private void OnDiscardEditsActioned(object? sender, RoutedEventArgs eventArgs)
        {
            _canClose = true;
            Close();
        }

        private async void OnSaveEditActioned(object? sender, RoutedEventArgs eventArgs) => await SaveOriginal_async();

        private async Task SaveOriginal_async()
        {
            if (FILE is null || !HasEdits || _isBusy)
            {
                return;
            }

            BeginSave();
            string? savedHash = null;
            try
            {
                var saved = await FILE.TrySaveOriginal_async(DOCUMENT_PATH, DOCUMENT_ROOT, Draft);
                if (saved is { } result)
                {
                    savedHash = result.Hash;
                    SavedText = result.Text;
                }
                else
                {
                    OriginalChanged = true;
                    ShowEditError(AppText.Get("UiEditConflict"));
                }
            }
            catch (EncoderFallbackException)
            {
                ShowEditError(AppText.Get("UiEditUnsupportedEncoding"));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                ShowEditError(AppText.Format("UiEditSaveError", exception.Message));
            }
            finally
            {
                EndSave();
            }

            if (savedHash is not null)
            {
                _canClose = true;
                Close(savedHash);
            }
        }

        private async void OnSaveEditCopyActioned(object? sender, RoutedEventArgs eventArgs)
        {
            if (FILE is null || !HasEdits || _isBusy)
            {
                return;
            }

            BeginSave();
            bool saved = false;
            try
            {
                var options = new FilePickerSaveOptions
                {
                    Title = AppText.Get("UiEditSaveCopy"),
                    SuggestedFileName = AppText.Format("UiEditCopyName", Path.GetFileNameWithoutExtension(DOCUMENT_PATH)),
                    DefaultExtension = "md",
                    FileTypeChoices = new[] { new FilePickerFileType("Markdown") { Patterns = new[] { "*.md", "*.markdown" } } }
                };
                IStorageFile? file = await StorageProvider.SaveFilePickerAsync(options);
                if (file is null)
                {
                    return;
                }
                if (file.TryGetLocalPath() is not { } path || !LocalDocumentPaths.IsSupportedDocument(path) || LocalDocumentPaths.IsPlainText(path))
                {
                    ShowEditError(AppText.Get("UiEditCopyPath"));
                    return;
                }
                if (string.Equals(path, DOCUMENT_PATH, StringComparison.OrdinalIgnoreCase) || File.Exists(path))
                {
                    ShowEditError(AppText.Get("UiEditCopyExists"));
                    return;
                }

                await FILE.SaveCopy_async(path, Draft);
                saved = true;
            }
            catch (EncoderFallbackException)
            {
                ShowEditError(AppText.Get("UiEditUnsupportedEncoding"));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                ShowEditError(AppText.Format("UiEditSaveError", exception.Message));
            }
            finally
            {
                EndSave();
            }

            if (saved)
            {
                _canClose = true;
                Close();
            }
        }

        private void BeginSave()
        {
            _isBusy = true;
            _discardPanel.IsVisible = false;
            UpdateEditControls();
        }

        private void EndSave()
        {
            _isBusy = false;
            UpdateEditControls();
        }

        private void ShowEditError(string message)
        {
            _canSaveCopy = true;
            _editErrorTxt.Text = message;
            _editErrorTxt.IsVisible = true;
        }

        private void UpdateEditControls()
        {
            bool hasEdits = HasEdits;
            if (!hasEdits)
            {
                _discardPanel.IsVisible = false;
            }
            _saveEditBtn.IsEnabled = !_isBusy && hasEdits;
            _saveCopyBtn.IsVisible = _canSaveCopy;
            _saveCopyBtn.IsEnabled = !_isBusy && hasEdits;
            _closeEditBtn.IsEnabled = !_isBusy;
            _markdownInput.IsReadOnly = _isBusy;
            _editStateTxt.Text = AppText.Get(_isBusy ? "UiEditSaving" : hasEdits ? "UiEditUnsaved" : "UiMarkdownSource");
        }
    }
}
