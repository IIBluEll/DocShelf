using System;
using System.IO;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private static bool IsDocumentMissing(string path)
        {
            try
            {
                return (File.GetAttributes(path) & FileAttributes.Directory) != 0;
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return false;
            }
        }

        private void ShowDocumentLoadError(string message)
        {
            _requestedReviewPath = null;
            ClearOpenDocumentReview();
            _displayedPage = null;
            _readyPage = null;
            _documentLoadErrorTxt.Text = message;
            SetDocumentOutline(null);
            UpdateDocumentControls();
            UpdateDocumentLibraryControls();
            SetDocumentStatus(message);
        }
    }
}
