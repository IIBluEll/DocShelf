using System;
using System.Diagnostics;
using System.IO;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private static readonly string USER_GUIDE_MARKER_PATH = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocShelf", "user-guide-opened");
        private bool _userGuideOpened;
        private UserGuideView? _userGuideView;

        private void OnOpenUserGuideActioned(object? sender, RoutedEventArgs eventArgs)
        {
            ShowUserGuide();
        }

        private void ShowUserGuide()
        {
            if (_userGuideView is not null)
            {
                return;
            }

            DismissSidebarPage();
            var view = new UserGuideView(GetDocumentAppearance());
            view.CloseRequested += CloseSidebarPage;
            _userGuideView = view;
            _userGuideHost.Content = view;
            UpdateDocumentControls();
            UpdateDocumentLibraryControls();
            Dispatcher.UIThread.Post(() =>
            {
                if (!_isClosed && _userGuideView == view)
                {
                    view.OpenFirstTopic();
                    RecordUserGuideOpened();
                }
            }, DispatcherPriority.Loaded);
        }

        private void RecordUserGuideOpened()
        {
            if (_userGuideOpened || File.Exists(USER_GUIDE_MARKER_PATH))
            {
                return;
            }

            _userGuideOpened = true;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(USER_GUIDE_MARKER_PATH)!);
                using var marker = File.Open(USER_GUIDE_MARKER_PATH, FileMode.OpenOrCreate, FileAccess.Write);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning(AppText.Get("UiGuideSaveStartupLog"), exception.Message);
            }
        }

        private bool DismissUserGuide()
        {
            if (_userGuideView is not { } view)
            {
                return false;
            }

            view.CloseRequested -= CloseSidebarPage;
            _userGuideView = null;
            _userGuideHost.Content = null;
            view.Dispose();
            return true;
        }
    }
}
