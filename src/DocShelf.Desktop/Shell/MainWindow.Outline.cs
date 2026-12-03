using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DocShelf.Core;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private readonly Dictionary<string, OutlineNode> OUTLINE_NODES = new(StringComparer.Ordinal);
        private string? _outlineDocumentPath;

        private sealed record OutlineNode(TocItem Heading, TreeViewItem Item, OutlineNode? Parent);

        private void SetDocumentOutline(PreviewPage? page)
        {
            var collapsed = new HashSet<string>(StringComparer.Ordinal);
            if (page is not null && string.Equals(_outlineDocumentPath, page.DocumentPath, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var node in OUTLINE_NODES.Values)
                {
                    if (!node.Item.IsExpanded)
                    {
                        collapsed.Add(node.Heading.Anchor);
                    }
                }
            }

            _outlineDocumentPath = page?.DocumentPath;
            _tocTree.Items.Clear();
            OUTLINE_NODES.Clear();
            _tocEmptyTxt.Visibility = page?.Headings.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (page is null)
            {
                return;
            }

            var ancestors = new Stack<OutlineNode>();
            foreach (TocItem heading in page.Headings)
            {
                while (ancestors.TryPeek(out OutlineNode? ancestor) && ancestor.Heading.Level >= heading.Level)
                {
                    ancestors.Pop();
                }

                ancestors.TryPeek(out OutlineNode? parent);
                var item = new TreeViewItem
                {
                    Header = heading.Title,
                    ToolTip = heading.Title,
                    Tag = heading,
                    IsExpanded = !collapsed.Contains(heading.Anchor)
                };
                var node = new OutlineNode(heading, item, parent);
                (parent?.Item.Items ?? _tocTree.Items).Add(item);
                OUTLINE_NODES.Add(heading.Anchor, node);
                ancestors.Push(node);
                item.Expanded += OnOutlineBranchChangedActioned;
                item.Collapsed += OnOutlineBranchChangedActioned;
            }
        }

        private void UpdateOutlineSelection(ReadingPosition position)
        {
            string? anchor = position.SourceIsActive ? position.SourceAnchor : position.Anchor;
            TreeViewItem? target = null;
            if (anchor is not null && OUTLINE_NODES.TryGetValue(anchor, out OutlineNode? node))
            {
                target = node.Item;
                for (OutlineNode? parent = node.Parent; parent is not null; parent = parent.Parent)
                {
                    if (!parent.Item.IsExpanded)
                    {
                        target = parent.Item;
                    }
                }
            }

            if (ReferenceEquals(_tocTree.SelectedItem, target))
            {
                return;
            }
            if (target is not null)
            {
                target.IsSelected = true;
                if (_tocTree.IsVisible)
                {
                    target.BringIntoView();
                }
            }
            else if (_tocTree.SelectedItem is TreeViewItem previouslySelected)
            {
                previouslySelected.IsSelected = false;
            }
        }

        private void OnOutlineBranchChangedActioned(object sender, RoutedEventArgs eventArgs)
        {
            if (ReferenceEquals(sender, eventArgs.OriginalSource) && _readyPage is not null && _activeDocumentTab is { } tab)
            {
                UpdateOutlineSelection(tab.Position);
            }
        }

        private async void OnTocMouseUpActioned(object sender, MouseButtonEventArgs eventArgs)
        {
            for (var element = eventArgs.OriginalSource as DependencyObject; element is not null; element = GetHitParent(element))
            {
                if (element is ToggleButton || ReferenceEquals(element, _tocTree))
                {
                    return;
                }
                if (element is TreeViewItem { Tag: TocItem heading })
                {
                    await JumpToHeading_async(heading.Anchor);
                    return;
                }
            }
        }

        private static DependencyObject? GetHitParent(DependencyObject element)
        {
            return element switch
            {
                Visual => VisualTreeHelper.GetParent(element),
                FrameworkContentElement content => content.Parent,
                _ => null
            };
        }

        private async void OnTocKeyDownActioned(object sender, KeyEventArgs eventArgs)
        {
            if (eventArgs.Key == Key.Enter && _tocTree.SelectedItem is TreeViewItem { Tag: TocItem heading })
            {
                eventArgs.Handled = true;
                await JumpToHeading_async(heading.Anchor);
            }
        }
    }
}
