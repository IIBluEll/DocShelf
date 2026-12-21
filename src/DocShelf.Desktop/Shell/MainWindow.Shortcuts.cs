using Avalonia;
using Avalonia.Automation;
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
    public partial class MainWindow
    {
        private const double SIDEBAR_MIN_WIDTH = 145;
        private const double SIDEBAR_SPLITTER_WIDTH = 4;
        private const double COLLAPSED_TOC_WIDTH = 44;
        private const double DOCUMENT_MIN_WIDTH = 280;
        private double _workspaceSidebarWidth = 270;
        private double _tocSidebarWidth = 248;
        private bool _showTocSidebar = true;

        private void OnWindowKeyDownActioned(object? sender, KeyEventArgs eventArgs)
        {
            const KeyModifiers CONTROL_SHIFT = KeyModifiers.Control | KeyModifiers.Shift;
            Action? action = (eventArgs.Key, eventArgs.KeyModifiers.HasFlag(KeyModifiers.Meta) && OperatingSystem.IsMacOS()
                ? (eventArgs.KeyModifiers & ~KeyModifiers.Meta) | KeyModifiers.Control : eventArgs.KeyModifiers) switch
            {
                (Key.F, KeyModifiers.Control) => async () => await OpenDocumentFind_async(),
                (Key.O, KeyModifiers.Control) => async () => await OpenFilePicker_async(),
                (Key.K, KeyModifiers.Control) => FocusWorkspaceSearch,
                (Key.B, KeyModifiers.Control) => ToggleWorkspaceSidebar,
                (Key.W, KeyModifiers.Control) when IsSidebarPageOpen => CloseSidebarPage,
                (Key.W, KeyModifiers.Control) => async () => await CloseActiveDocumentTab_async(),
                (Key.Tab, KeyModifiers.Control) => async () => await SwitchDocumentTab_async(1),
                (Key.Tab, CONTROL_SHIFT) => async () => await SwitchDocumentTab_async(-1),
                (Key.T, CONTROL_SHIFT) => async () => await ReopenClosedDocumentTab_async(),
                (Key.F5, KeyModifiers.None) when !IsSidebarPageOpen && !IsDocumentReviewOpen && CurrentDocumentPath is not null => async () => await RefreshDocument_async(checkHistory: true),
                _ => null
            };

            if (action is null)
            {
                return;
            }

            eventArgs.Handled = true;
            if (!_isClosed)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (!_isClosed)
                    {
                        action();
                    }
                }, DispatcherPriority.Input);
            }
        }

        private async void OnPreviewShortcutActioned(string key)
        {
            if (_isClosed || IsSidebarPageOpen)
            {
                return;
            }

            switch (key)
            {
                case "f": await OpenDocumentFind_async(); break;
                case "o": await OpenFilePicker_async(); break;
                case "k": FocusWorkspaceSearch(); break;
                case "b": ToggleWorkspaceSidebar(); break;
                case "w": await CloseActiveDocumentTab_async(); break;
                case "tab": await SwitchDocumentTab_async(1); break;
                case "shift+tab": await SwitchDocumentTab_async(-1); break;
                case "shift+t": await ReopenClosedDocumentTab_async(); break;
                case "f5": await RefreshDocument_async(checkHistory: true); break;
            }
        }

        private void FocusWorkspaceSearch()
        {
            ShowWorkspaceSearchPanel();
            Dispatcher.UIThread.Post(() =>
            {
                if (!_isClosed)
                {
                    _workspaceSearchInput.Focus();
                    _workspaceSearchInput.SelectAll();
                }
            }, DispatcherPriority.Input);
        }

        private void OnFocusWorkspaceSearchActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_workspaceSearchExpander.IsExpanded)
            {
                _workspaceSearchExpander.IsExpanded = false;
                _workspaceSearchExpander.IsVisible = false;
                _workspaceSearchBtn.Focus();
                return;
            }

            FocusWorkspaceSearch();
        }

        private void ShowWorkspaceSearchPanel()
        {
            if (!_workspaceSidebar.IsVisible)
            {
                ToggleWorkspaceSidebar();
            }

            _workspaceSearchExpander.IsVisible = true;
            _workspaceSearchExpander.IsExpanded = true;
        }

        private void OnToggleWorkspaceSidebarActioned(object sender, RoutedEventArgs eventArgs)
        {
            ToggleWorkspaceSidebar();
        }

        private void ToggleWorkspaceSidebar()
        {
            bool show = !_workspaceSidebar.IsVisible;
            SetSidebarVisibility(_workspaceSidebar, _readerLayout.ColumnDefinitions[0], _workspaceSplitter, _readerLayout.ColumnDefinitions[1],
                _workspaceSidebarWidth, show);
            string label = show ? "UiCollapseWorkspaces" : "UiExpandWorkspaces";
            _toggleWorkspaceSidebarMenuItem.SetResourceReference(HeaderedSelectingItemsControl.HeaderProperty, label);
            _workspaceSidebarToggleBtn.SetResourceReference(AutomationProperties.NameProperty, label);
            _workspaceSidebarToggleBtn.SetResourceReference(ToolTip.TipProperty, label);
            FitReaderSidebars();
        }

        private void OnToggleTocSidebarActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (_activeDocumentTab is null || IsDocumentReviewOpen)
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
                Dispatcher.UIThread.Post(() =>
                {
                    if (_tocTree.IsVisible && ReferenceEquals(_tocTree.SelectedItem, heading))
                    {
                        heading.BringIntoView();
                    }
                }, DispatcherPriority.Loaded);
            }
        }

        private void UpdateTocVisibility()
        {
            bool hasDocument = !IsSidebarPageOpen && _activeDocumentTab is not null;
            bool showOutline = hasDocument && (_showTocSidebar || IsDocumentReviewOpen);
            bool showRail = hasDocument && !showOutline;
            SetSidebarVisibility(_tocSidebar, _readerLayout.ColumnDefinitions[4], _tocSplitter, _readerLayout.ColumnDefinitions[3], _tocSidebarWidth,
                showOutline);
            _tocRail.IsVisible = showRail;
            if (!showOutline)
            {
                _readerLayout.ColumnDefinitions[4].Width = new GridLength(showRail ? COLLAPSED_TOC_WIDTH : 0);
            }
            _toggleTocSidebarBtn.SetResourceReference(HeaderedSelectingItemsControl.HeaderProperty, _showTocSidebar ? "UiCollapseOutline" : "UiExpandOutline");
            _toggleTocSidebarBtn.IsEnabled = hasDocument && !IsDocumentReviewOpen;
            FitReaderSidebars();
        }

        private static void SetSidebarVisibility(Control panel, ColumnDefinition column, GridSplitter splitter,
            ColumnDefinition splitterColumn, double width, bool show)
        {
            if (show == (panel.IsVisible))
            {
                return;
            }

            panel.IsVisible = show;
            splitter.IsVisible = panel.IsVisible;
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

        private void OnSidebarResizeCompletedActioned(object sender, VectorEventArgs eventArgs)
        {
            if (sender == _workspaceSplitter)
            {
                _workspaceSidebarWidth = Math.Max(SIDEBAR_MIN_WIDTH, _readerLayout.ColumnDefinitions[0].ActualWidth);
            }
            else if (sender == _tocSplitter)
            {
                _tocSidebarWidth = Math.Max(SIDEBAR_MIN_WIDTH, _readerLayout.ColumnDefinitions[4].ActualWidth);
            }

            FitReaderSidebars();
        }

        private void FitReaderSidebars()
        {
            if (_readerLayout.Bounds.Width <= 0)
            {
                return;
            }

            bool workspaceVisible = _workspaceSidebar.IsVisible;
            bool tocVisible = _tocSidebar.IsVisible;
            double workspaceExtra = workspaceVisible ? _workspaceSidebarWidth - SIDEBAR_MIN_WIDTH : 0;
            double tocExtra = tocVisible ? _tocSidebarWidth - SIDEBAR_MIN_WIDTH : 0;
            int count = (workspaceVisible ? 1 : 0) + (tocVisible ? 1 : 0);
            double railWidth = _tocRail.IsVisible ? COLLAPSED_TOC_WIDTH : 0;
            double available = _readerLayout.Bounds.Width - DOCUMENT_MIN_WIDTH - railWidth - count * (SIDEBAR_MIN_WIDTH + SIDEBAR_SPLITTER_WIDTH);
            double extra = workspaceExtra + tocExtra;
            double scale = extra > 0 ? Math.Clamp(available / extra, 0, 1) : 0;
            if (workspaceVisible)
            {
                _readerLayout.ColumnDefinitions[0].Width = new GridLength(SIDEBAR_MIN_WIDTH + workspaceExtra * scale);
            }
            if (tocVisible)
            {
                _readerLayout.ColumnDefinitions[4].Width = new GridLength(SIDEBAR_MIN_WIDTH + tocExtra * scale);
            }
        }
    }
}
