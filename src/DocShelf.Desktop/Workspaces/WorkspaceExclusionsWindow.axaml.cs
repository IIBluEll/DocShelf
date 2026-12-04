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
using System.Linq;

namespace DocShelf.Desktop
{
    public partial class WorkspaceExclusionsWindow : Window
    {
        public WorkspaceExclusionsWindow() : this(WorkspaceStore.DefaultExcludedDirectories.ToArray())
        {
        }

        public WorkspaceExclusionsWindow(string[] names)
        {
            InitializeComponent();
            _excludedFoldersInput.Text = string.Join(Environment.NewLine, names);
        }

        public string[] ExcludedDirectories { get; private set; } = Array.Empty<string>();

        private void OnRestoreDefaultsActioned(object sender, RoutedEventArgs eventArgs)
        {
            _excludedFoldersInput.Text = string.Join(Environment.NewLine, WorkspaceStore.DefaultExcludedDirectories);
            _exclusionErrorTxt.Text = string.Empty;
        }

        private void OnCancelActioned(object sender, RoutedEventArgs eventArgs) => Close(false);

        private void OnApplyActioned(object sender, RoutedEventArgs eventArgs)
        {
            string[] names = (_excludedFoldersInput.Text ?? string.Empty)
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            string? invalidName = names.FirstOrDefault(name => !WorkspaceStore.IsValidExcludedDirectoryName(name));
            if (invalidName is not null)
            {
                _exclusionErrorTxt.Text = AppText.Format("UiCheckFolderName", invalidName);
                return;
            }

            ExcludedDirectories = names;
            Close(true);
        }
    }
}
