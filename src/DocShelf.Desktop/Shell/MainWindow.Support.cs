using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const string SUPPORT_URL = "https://buymeacoffee.com/hmlee4135";
        private bool _showSupportPage;

        private bool IsSettingsOrSupportOpen => _settingsView is not null || _showSupportPage;

        private void OnShowSupportActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_showSupportPage)
            {
                return;
            }

            DismissReaderSettings();
            _showSupportPage = true;
            UpdateDocumentControls();
            UpdateDocumentLibraryControls();
        }

        private bool DismissSettingsOrSupport()
        {
            if (_showSupportPage)
            {
                _showSupportPage = false;
                return true;
            }

            return DismissReaderSettings();
        }

        private void OnOpenSupportLinkActioned(object sender, RoutedEventArgs eventArgs)
        {
            _supportStatusTxt.Visibility = Visibility.Collapsed;
            try
            {
                Process.Start(new ProcessStartInfo(SUPPORT_URL) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
            {
                _supportStatusTxt.Visibility = Visibility.Visible;
            }
        }
    }
}
