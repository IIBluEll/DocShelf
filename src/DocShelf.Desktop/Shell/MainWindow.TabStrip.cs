using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private Point? _tabPressPosition;
        private Vector _tabPressScrollOffset;
        private DocumentTab? _pressedTab;
        private bool _isTabStripDragging;

        private ScrollViewer? FindTabStripScrollViewer() => _documentTabList.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

        private void RegisterTabStripHandlers()
        {
            _documentTabList.AddHandler(PointerPressedEvent, OnTabStripPointerPressedActioned, RoutingStrategies.Tunnel);
            _documentTabList.AddHandler(PointerMovedEvent, OnTabStripPointerMovedActioned, RoutingStrategies.Tunnel);
            _documentTabList.AddHandler(PointerReleasedEvent, OnTabStripPointerReleasedActioned, RoutingStrategies.Tunnel);
            _documentTabList.PointerCaptureLost += (_, _) => ResetTabStripDrag();
        }

        private void OnTabStripPointerPressedActioned(object? sender, PointerPressedEventArgs eventArgs)
        {
            if (!eventArgs.GetCurrentPoint(_documentTabList).Properties.IsLeftButtonPressed
                || FindTabStripScrollViewer() is not { } scrollViewer || scrollViewer.Extent.Width <= scrollViewer.Viewport.Width)
            {
                return;
            }

            DocumentTab? pressed = null;
            for (var element = eventArgs.Source as Visual; element is not null && element != _documentTabList; element = element.GetVisualParent())
            {
                if (element is Button)
                {
                    return;
                }
                if (element is ListBoxItem { DataContext: DocumentTab tab })
                {
                    pressed = tab;
                    break;
                }
            }

            _tabPressPosition = eventArgs.GetPosition(_documentTabList);
            _tabPressScrollOffset = scrollViewer.Offset;
            _pressedTab = pressed;
            eventArgs.Pointer.Capture(_documentTabList);
            eventArgs.Handled = true;
        }

        private void OnTabStripPointerMovedActioned(object? sender, PointerEventArgs eventArgs)
        {
            if (_tabPressPosition is not { } start || FindTabStripScrollViewer() is not { } scrollViewer)
            {
                return;
            }

            double delta = eventArgs.GetPosition(_documentTabList).X - start.X;
            if (_isTabStripDragging || Math.Abs(delta) >= 4)
            {
                _isTabStripDragging = true;
                double maximum = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
                scrollViewer.Offset = new Vector(Math.Clamp(_tabPressScrollOffset.X - delta, 0, maximum), _tabPressScrollOffset.Y);
                eventArgs.Handled = true;
            }
        }

        private void OnTabStripPointerReleasedActioned(object? sender, PointerReleasedEventArgs eventArgs)
        {
            if (_tabPressPosition is null)
            {
                return;
            }

            DocumentTab? clicked = _isTabStripDragging ? null : _pressedTab;
            ResetTabStripDrag();
            eventArgs.Pointer.Capture(null);
            eventArgs.Handled = true;
            if (clicked is not null && DOCUMENT_TABS.Contains(clicked)
                && new Rect(_documentTabList.Bounds.Size).Contains(eventArgs.GetPosition(_documentTabList)))
            {
                _documentTabList.SelectedItem = clicked;
            }
        }

        private void ResetTabStripDrag()
        {
            _tabPressPosition = null;
            _pressedTab = null;
            _isTabStripDragging = false;
        }
    }
}
