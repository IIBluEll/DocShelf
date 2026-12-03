using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private Point? _tabPressPosition;
        private double _tabPressScrollOffset;
        private ListBoxItem? _pressedTabItem;
        private bool _isTabStripDragging;

        private ScrollViewer? FindTabStripScrollViewer()
        {
            return _documentTabList.Template?.FindName("PART_ScrollViewer", _documentTabList) as ScrollViewer;
        }

        private void OnTabStripMouseDownActioned(object sender, MouseButtonEventArgs eventArgs)
        {
            if (FindTabStripScrollViewer() is not { ScrollableWidth: > 0 } scrollViewer)
            {
                return;
            }

            ListBoxItem? pressedItem = null;
            for (var element = eventArgs.OriginalSource as DependencyObject; element is not null; element = GetHitParent(element))
            {
                if (element is ButtonBase)
                {
                    return;
                }
                if (element is ListBoxItem tabItem)
                {
                    pressedItem = tabItem;
                    break;
                }
                if (ReferenceEquals(element, _documentTabList))
                {
                    break;
                }
            }

            if (_documentTabList.CaptureMouse())
            {
                _tabPressPosition = eventArgs.GetPosition(_documentTabList);
                _tabPressScrollOffset = scrollViewer.HorizontalOffset;
                _pressedTabItem = pressedItem;
                eventArgs.Handled = true;
            }
        }

        private void OnTabStripMouseMoveActioned(object sender, MouseEventArgs eventArgs)
        {
            if (_tabPressPosition is not Point start || eventArgs.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            double deltaX = eventArgs.GetPosition(_documentTabList).X - start.X;
            if (!_isTabStripDragging)
            {
                if (Math.Abs(deltaX) < SystemParameters.MinimumHorizontalDragDistance)
                {
                    return;
                }
                _isTabStripDragging = true;
                _documentTabList.Cursor = Cursors.ScrollWE;
            }

            if (FindTabStripScrollViewer() is { } scrollViewer)
            {
                scrollViewer.ScrollToHorizontalOffset(Math.Clamp(_tabPressScrollOffset - deltaX, 0, scrollViewer.ScrollableWidth));
            }
            eventArgs.Handled = true;
        }

        private void OnTabStripMouseUpActioned(object sender, MouseButtonEventArgs eventArgs)
        {
            if (_tabPressPosition is null)
            {
                return;
            }

            ListBoxItem? clickedItem = _isTabStripDragging ? null : _pressedTabItem;
            _documentTabList.ReleaseMouseCapture();
            eventArgs.Handled = true;

            if (clickedItem is { IsVisible: true, DataContext: DocumentTab tab } && DOCUMENT_TABS.Contains(tab)
                && new Rect(_documentTabList.RenderSize).Contains(eventArgs.GetPosition(_documentTabList))
                && new Rect(clickedItem.RenderSize).Contains(eventArgs.GetPosition(clickedItem)))
            {
                _documentTabList.SelectedItem = tab;
                clickedItem.Focus();
            }
        }

        private void OnTabStripLostMouseCaptureActioned(object sender, MouseEventArgs eventArgs)
        {
            if (ReferenceEquals(eventArgs.OriginalSource, _documentTabList))
            {
                _tabPressPosition = null;
                _pressedTabItem = null;
                _isTabStripDragging = false;
                _documentTabList.ClearValue(CursorProperty);
            }
        }
    }
}
