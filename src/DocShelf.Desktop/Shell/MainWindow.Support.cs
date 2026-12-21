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

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const string SUPPORT_URL = "https://buymeacoffee.com/hmlee4135";
        private bool _showSupportPage;

        private bool IsSidebarPageOpen => _settingsView is not null || _showSupportPage || _userGuideView is not null;

        private void OnShowSupportActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_showSupportPage)
            {
                return;
            }

            DismissSidebarPage();
            _showSupportPage = true;
            UpdateDocumentControls();
            UpdateDocumentLibraryControls();
        }

        private bool DismissSidebarPage()
        {
            if (_showSupportPage)
            {
                _showSupportPage = false;
                return true;
            }

            return DismissUserGuide() || DismissReaderSettings();
        }

        private void OnOpenSupportLinkActioned(object sender, RoutedEventArgs eventArgs)
        {
            _supportStatusTxt.IsVisible = false;
            try
            {
                Process.Start(new ProcessStartInfo(SUPPORT_URL) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
            {
                _supportStatusTxt.IsVisible = true;
            }
        }
    }
}
