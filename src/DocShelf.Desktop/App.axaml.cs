using System;
using System.Threading;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace DocShelf.Desktop
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
            string modifier = OperatingSystem.IsMacOS() ? "⌘" : "Ctrl+";
            Resources["ShortcutOpen"] = modifier + "O";
            Resources["ShortcutSearch"] = modifier + "K";
            Resources["ShortcutFind"] = modifier + "F";
            Resources["ShortcutToggleSidebar"] = modifier + "B";
            Resources["ShortcutClose"] = modifier + "W";
            Resources["ShortcutNextTab"] = "Ctrl+Tab";
            Resources["ShortcutPreviousTab"] = "Ctrl+Shift+Tab";
            Resources["ShortcutReopenTab"] = modifier + (OperatingSystem.IsMacOS() ? "⇧T" : "Shift+T");
            KeyModifiers primary = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
            Resources["OpenFileGesture"] = new KeyGesture(Key.O, primary);
            Resources["ToggleWorkspaceGesture"] = new KeyGesture(Key.B, primary);
            Resources["FindDocumentGesture"] = new KeyGesture(Key.F, primary);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var window = new MainWindow();
                desktop.MainWindow = window;
                var documentRequests = new CancellationTokenSource();
                desktop.Exit += (_, _) => documentRequests.Cancel();
                _ = SingleInstance.ListenForDocuments_async(
                    path => Dispatcher.UIThread.Post(async () => await window.OpenActivatedDocument_async(path)), documentRequests.Token);
                if (this.TryGetFeature<IActivatableLifetime>() is { } activation)
                {
                    activation.Activated += async (_, args) =>
                    {
                        if (args is FileActivatedEventArgs files)
                        {
                            foreach (IStorageItem file in files.Files)
                            {
                                if (file.TryGetLocalPath() is { } path)
                                {
                                    await window.OpenActivatedDocument_async(path);
                                }
                            }
                        }
                    };
                }
            }

            base.OnFrameworkInitializationCompleted();
        }
    }
}
