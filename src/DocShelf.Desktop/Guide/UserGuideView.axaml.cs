using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DocShelf.Desktop
{
    public partial class UserGuideView : UserControl, IDisposable
    {
        private static readonly string GUIDE_ROOT = Path.Combine(AppContext.BaseDirectory, "Guide");
        private readonly DocumentAppearance APPEARANCE;
        private readonly PreviewHost PREVIEW;
        private CancellationTokenSource? _topicLoadCancellation;
        private PreviewPage? _topicPage;

        internal event Action? CloseRequested;

        internal UserGuideView(DocumentAppearance appearance)
        {
            InitializeComponent();
            APPEARANCE = appearance;
            PREVIEW = new PreviewHost(_guideWebView, appearance);
            PREVIEW.Failed += OnGuidePreviewFailedActioned;
            PREVIEW.ShortcutPressed += OnGuideShortcutActioned;
            _guideTopicsList.SelectionChanged += OnGuideTopicChangedActioned;
        }

        internal void OpenFirstTopic()
        {
            _guideTopicsList.SelectedIndex = 0;
            _guideTopicsList.Focus();
        }

        private async void OnGuideTopicChangedActioned(object? sender, SelectionChangedEventArgs eventArgs)
        {
            if (_guideTopicsList.SelectedItem is not ListBoxItem { Tag: string topic })
            {
                return;
            }

            _topicLoadCancellation?.Cancel();
            using var request = new CancellationTokenSource();
            _topicLoadCancellation = request;
            _topicPage = null;
            CancellationToken token = request.Token;
            _guideWebView.IsVisible = false;
            _guideStatusTxt.Text = AppText.Get("UiLoading");
            _guideStatusTxt.IsVisible = true;

            try
            {
                string path = Path.Combine(GUIDE_ROOT, AppText.LanguageCode, topic + ".md");
                string text = await File.ReadAllTextAsync(path, DocumentTextEncoding.UTF8_WITHOUT_BOM, token);
                var page = await Task.Run(() => new PreviewPage(text, path, GUIDE_ROOT, new ReadingPosition(), READING_MODE.READING, APPEARANCE, Encoding.UTF8.WebName, null), token);
                token.ThrowIfCancellationRequested();
                _topicPage = page;
                _guideStatusTxt.IsVisible = false;
                _guideWebView.IsVisible = true;
                await PREVIEW.Show_async(page, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException or InvalidOperationException or COMException or NotImplementedException)
            {
                if (!token.IsCancellationRequested)
                {
                    ShowGuideLoadError();
                }
            }
            finally
            {
                if (_topicLoadCancellation == request)
                {
                    _topicLoadCancellation = null;
                }
            }
        }

        private void OnGuidePreviewFailedActioned(PreviewPage page)
        {
            if (page == _topicPage)
            {
                ShowGuideLoadError();
            }
        }

        private void ShowGuideLoadError()
        {
            _guideWebView.IsVisible = false;
            _guideStatusTxt.Text = AppText.Get("UiGuideLoadError");
            _guideStatusTxt.IsVisible = true;
        }

        private void OnCloseGuideActioned(object? sender, RoutedEventArgs eventArgs)
        {
            CloseRequested?.Invoke();
        }

        private void OnGuideShortcutActioned(string key)
        {
            if (key == "w")
            {
                CloseRequested?.Invoke();
            }
        }

        public void Dispose()
        {
            _guideTopicsList.SelectionChanged -= OnGuideTopicChangedActioned;
            _topicLoadCancellation?.Cancel();
            _topicPage = null;
            PREVIEW.Dispose();
        }
    }
}
