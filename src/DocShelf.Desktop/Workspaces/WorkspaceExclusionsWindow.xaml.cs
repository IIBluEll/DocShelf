using System;
using System.Linq;
using System.Windows;

namespace DocShelf.Desktop
{
    public partial class WorkspaceExclusionsWindow : Window
    {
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

        private void OnApplyActioned(object sender, RoutedEventArgs eventArgs)
        {
            string[] names = _excludedFoldersInput.Text
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            string? invalidName = names.FirstOrDefault(name => !WorkspaceStore.IsValidExcludedDirectoryName(name));
            if (invalidName is not null)
            {
                _exclusionErrorTxt.Text = AppText.Format("UiCheckFolderName", invalidName);
                return;
            }

            ExcludedDirectories = names;
            DialogResult = true;
        }
    }
}
