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

namespace DocShelf.Desktop
{
    public partial class WorkspaceNameWindow : Window
    {
        private readonly string FOLDER_NAME;

        public WorkspaceNameWindow()
        {
            InitializeComponent();
            FOLDER_NAME = string.Empty;
        }

        internal WorkspaceNameWindow(RegisteredWorkspace workspace, bool adding = false) : this()
        {
            FOLDER_NAME = RegisteredWorkspace.GetFolderName(workspace.Path);
            _workspacePathTxt.Text = workspace.Path;
            _workspaceNameInput.Text = workspace.DisplayName;
            if (adding)
            {
                this.SetResourceReference(TitleProperty, "UiAddWorkspace");
                _confirmWorkspaceNameBtn.SetResourceReference(ContentControl.ContentProperty, "UiAdd");
            }
        }

        internal string? CustomName { get; private set; }

        private void OnLoadedActioned(object sender, RoutedEventArgs eventArgs)
        {
            _workspaceNameInput.Focus();
            _workspaceNameInput.SelectAll();
        }

        private void OnCancelActioned(object sender, RoutedEventArgs eventArgs) => Close(false);

        private void OnSaveActioned(object sender, RoutedEventArgs eventArgs)
        {
            string? name = RegisteredWorkspace.NormalizeName(_workspaceNameInput.Text);
            CustomName = string.Equals(name, FOLDER_NAME, StringComparison.Ordinal) ? null : name;
            Close(true);
        }
    }
}
