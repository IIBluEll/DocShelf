using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;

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
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var window = new MainWindow();
                desktop.MainWindow = window;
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
