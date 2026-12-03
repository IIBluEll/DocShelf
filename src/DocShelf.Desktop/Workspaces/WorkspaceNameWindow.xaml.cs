using System;
using System.Windows;

namespace DocShelf.Desktop
{
    public partial class WorkspaceNameWindow : Window
    {
        private readonly string FOLDER_NAME;

        internal WorkspaceNameWindow(RegisteredWorkspace workspace)
        {
            InitializeComponent();
            FOLDER_NAME = RegisteredWorkspace.GetFolderName(workspace.Path);
            _workspacePathTxt.Text = workspace.Path;
            _workspaceNameInput.Text = workspace.DisplayName;
        }

        internal string? CustomName { get; private set; }

        private void OnLoadedActioned(object sender, RoutedEventArgs eventArgs)
        {
            _workspaceNameInput.Focus();
            _workspaceNameInput.SelectAll();
        }

        private void OnSaveActioned(object sender, RoutedEventArgs eventArgs)
        {
            string? name = RegisteredWorkspace.NormalizeName(_workspaceNameInput.Text);
            CustomName = string.Equals(name, FOLDER_NAME, StringComparison.Ordinal) ? null : name;
            DialogResult = true;
        }
    }
}
