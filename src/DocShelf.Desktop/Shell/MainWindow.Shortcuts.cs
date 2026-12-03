using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private const double SIDEBAR_MIN_WIDTH = 145;
        private const double SIDEBAR_SPLITTER_WIDTH = 4;
        private const double COLLAPSED_TOC_WIDTH = 44;
        private const double DOCUMENT_MIN_WIDTH = 280;
        private double _workspaceSidebarWidth = 270;
        private double _tocSidebarWidth = 248;
        private bool _showTocSidebar = true;

        private void OnWindowKeyDownActioned(object sender, KeyEventArgs eventArgs)
        {
            const ModifierKeys CONTROL_SHIFT = ModifierKeys.Control | ModifierKeys.Shift;
            Action? action = (eventArgs.Key, Keyboard.Modifiers) switch
            {
                (Key.F, ModifierKeys.Control) => async () => await OpenDocumentFind_async(),
                (Key.O, ModifierKeys.Control) => async () => await OpenFilePicker_async(),
                (Key.K, ModifierKeys.Control) => FocusWorkspaceSearch,
                (Key.B, ModifierKeys.Control) => ToggleWorkspaceSidebar,
                (Key.W, ModifierKeys.Control) when IsSettingsOrSupportOpen => CloseSettingsOrSupport,
                (Key.W, ModifierKeys.Control) => async () => await CloseActiveDocumentTab_async(),
                (Key.Tab, ModifierKeys.Control) => async () => await SwitchDocumentTab_async(1),
                (Key.Tab, CONTROL_SHIFT) => async () => await SwitchDocumentTab_async(-1),
                (Key.T, CONTROL_SHIFT) => async () => await ReopenClosedDocumentTab_async(),
                (Key.F5, ModifierKeys.None) when !IsSettingsOrSupportOpen && CurrentDocumentPath is not null => async () => await RefreshDocument_async(),
                _ => null
            };

            if (action is null)
            {
                return;
            }

            eventArgs.Handled = true;
            if (!eventArgs.IsRepeat)
            {
                // WebView2 also forwards accelerator keys here. Return before calling back into it.
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    if (!_isClosed)
                    {
                        action();
                    }
                }));
            }
        }

        private void FocusWorkspaceSearch()
        {
            ShowWorkspaceSearchPanel();
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (!_isClosed)
                {
                    _workspaceSearchInput.Focus();
                    _workspaceSearchInput.SelectAll();
                }
            }));
        }

        private void OnFocusWorkspaceSearchActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_workspaceSearchExpander.IsExpanded)
            {
                _workspaceSearchExpander.IsExpanded = false;
                _workspaceSearchExpander.Visibility = Visibility.Collapsed;
                return;
            }

            FocusWorkspaceSearch();
        }

        private void ShowWorkspaceSearchPanel()
        {
            if (_workspaceSidebar.Visibility != Visibility.Visible)
            {
                ToggleWorkspaceSidebar();
            }

            _workspaceSearchExpander.Visibility = Visibility.Visible;
            _workspaceSearchExpander.IsExpanded = true;
        }

        private void OnToggleWorkspaceSidebarActioned(object sender, RoutedEventArgs eventArgs)
        {
            ToggleWorkspaceSidebar();
        }

        private void ToggleWorkspaceSidebar()
        {
            bool show = _workspaceSidebar.Visibility != Visibility.Visible;
            SetSidebarVisibility(_workspaceSidebar, _workspaceSidebarColumn, _workspaceSplitter, _workspaceSplitterColumn,
                _workspaceSidebarWidth, show);
            _toggleWorkspaceSidebarBtn.SetResourceReference(HeaderedItemsControl.HeaderProperty, show ? "UiCollapseWorkspaces" : "UiExpandWorkspaces");
            FitReaderSidebars();
        }

        private void OnToggleTocSidebarActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_activeDocumentTab is null)
            {
                return;
            }

            _showTocSidebar = !_showTocSidebar;
            UpdateTocVisibility();
            if (sender == _collapseTocBtn || sender == _expandTocBtn)
            {
                (_showTocSidebar ? _collapseTocBtn : _expandTocBtn).Focus();
            }

            if (_showTocSidebar && _tocTree.SelectedItem is TreeViewItem heading)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    if (_tocTree.IsVisible && ReferenceEquals(_tocTree.SelectedItem, heading))
                    {
                        heading.BringIntoView();
                    }
                }));
            }
        }

        private void UpdateTocVisibility()
        {
            bool hasDocument = !IsSettingsOrSupportOpen && _activeDocumentTab is not null;
            bool showOutline = hasDocument && _showTocSidebar;
            bool showRail = hasDocument && !_showTocSidebar;
            SetSidebarVisibility(_tocSidebar, _tocSidebarColumn, _tocSplitter, _tocSplitterColumn, _tocSidebarWidth,
                showOutline);
            _tocRail.Visibility = showRail ? Visibility.Visible : Visibility.Collapsed;
            if (!showOutline)
            {
                _tocSidebarColumn.Width = new GridLength(showRail ? COLLAPSED_TOC_WIDTH : 0);
            }
            _toggleTocSidebarBtn.SetResourceReference(HeaderedItemsControl.HeaderProperty, _showTocSidebar ? "UiCollapseOutline" : "UiExpandOutline");
            _toggleTocSidebarBtn.IsEnabled = hasDocument;
            FitReaderSidebars();
        }

        private static void SetSidebarVisibility(FrameworkElement panel, ColumnDefinition column, GridSplitter splitter,
            ColumnDefinition splitterColumn, double width, bool show)
        {
            if (show == (panel.Visibility == Visibility.Visible))
            {
                return;
            }

            panel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            splitter.Visibility = panel.Visibility;
            column.MinWidth = show ? SIDEBAR_MIN_WIDTH : 0;
            column.Width = new GridLength(show ? width : 0);
            splitterColumn.Width = new GridLength(show ? SIDEBAR_SPLITTER_WIDTH : 0);
        }

        private void OnReaderLayoutSizeChangedActioned(object sender, SizeChangedEventArgs eventArgs)
        {
            if (eventArgs.WidthChanged)
            {
                FitReaderSidebars();
            }
        }

        private void OnSidebarResizeCompletedActioned(object sender, DragCompletedEventArgs eventArgs)
        {
            if (sender == _workspaceSplitter)
            {
                _workspaceSidebarWidth = Math.Max(SIDEBAR_MIN_WIDTH, _workspaceSidebarColumn.ActualWidth);
            }
            else if (sender == _tocSplitter)
            {
                _tocSidebarWidth = Math.Max(SIDEBAR_MIN_WIDTH, _tocSidebarColumn.ActualWidth);
            }

            FitReaderSidebars();
        }

        private void FitReaderSidebars()
        {
            if (_readerLayout.ActualWidth <= 0)
            {
                return;
            }

            bool workspaceVisible = _workspaceSidebar.Visibility == Visibility.Visible;
            bool tocVisible = _tocSidebar.Visibility == Visibility.Visible;
            double workspaceExtra = workspaceVisible ? _workspaceSidebarWidth - SIDEBAR_MIN_WIDTH : 0;
            double tocExtra = tocVisible ? _tocSidebarWidth - SIDEBAR_MIN_WIDTH : 0;
            int count = (workspaceVisible ? 1 : 0) + (tocVisible ? 1 : 0);
            double railWidth = _tocRail.Visibility == Visibility.Visible ? COLLAPSED_TOC_WIDTH : 0;
            double available = _readerLayout.ActualWidth - DOCUMENT_MIN_WIDTH - railWidth - count * (SIDEBAR_MIN_WIDTH + SIDEBAR_SPLITTER_WIDTH);
            double extra = workspaceExtra + tocExtra;
            double scale = extra > 0 ? Math.Clamp(available / extra, 0, 1) : 0;
            if (workspaceVisible)
            {
                _workspaceSidebarColumn.Width = new GridLength(SIDEBAR_MIN_WIDTH + workspaceExtra * scale);
            }
            if (tocVisible)
            {
                _tocSidebarColumn.Width = new GridLength(SIDEBAR_MIN_WIDTH + tocExtra * scale);
            }
        }
    }
}
