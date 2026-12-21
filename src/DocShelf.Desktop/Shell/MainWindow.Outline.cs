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
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DocShelf.Core;

namespace DocShelf.Desktop
{
    public partial class MainWindow
    {
        private readonly Dictionary<string, OutlineNode> OUTLINE_NODES = new(StringComparer.Ordinal);
        private string? _outlineDocumentPath;

        private sealed record OutlineNode(TocItem Heading, TreeViewItem Item, OutlineNode? Parent, MenuItem FavoriteAction);

        private async Task JumpToSection_async(PreviewPage page, SectionReference section)
        {
            TocItem? heading = page.Headings.FirstOrDefault(item => item.Anchor == section.Anchor && item.Title == section.Title);
            if (heading is null)
            {
                TocItem[] sameTitles = page.Headings.Where(item => item.Title == section.Title).Take(2).ToArray();
                if (sameTitles.Length != 1)
                {
                    SetDocumentStatus(AppText.Format("UiSectionUnavailable", section.Title));
                    return;
                }
                heading = sameTitles[0];
            }

            await JumpToHeading_async(heading.Anchor);
        }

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
            _tocTree.SelectedItem = null;
            _tocTree.Items.Clear();
            OUTLINE_NODES.Clear();
            _tocEmptyTxt.IsVisible = page?.Headings.Count == 0;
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
                    Tag = heading,
                    IsExpanded = !collapsed.Contains(heading.Anchor)
                };
                ToolTip.SetTip(item, heading.Title);
                var favorite = new MenuItem { CommandParameter = heading };
                favorite.Click += OnToggleSectionFavoriteActioned;
                item.ContextRequested += OnTreeItemContextRequestedActioned;
                item.ContextMenu = new ContextMenu { ItemsSource = new[] { favorite } };
                var node = new OutlineNode(heading, item, parent, favorite);
                UpdateOutlineSectionFavorite(node, page.DocumentPath);
                (parent?.Item.Items ?? _tocTree.Items).Add(item);
                OUTLINE_NODES.Add(heading.Anchor, node);
                ancestors.Push(node);
                item.Expanded += OnOutlineBranchChangedActioned;
                item.Collapsed += OnOutlineBranchChangedActioned;
            }
        }

        private void RefreshOutlineSectionFavorites()
        {
            if (_outlineDocumentPath is { } path)
            {
                foreach (OutlineNode node in OUTLINE_NODES.Values)
                {
                    UpdateOutlineSectionFavorite(node, path);
                }
            }
        }

        private void UpdateOutlineSectionFavorite(OutlineNode node, string path)
        {
            bool isFavorite = FindSectionFavorite(path, node.Heading.Anchor) is not null;
            node.Item.Header = isFavorite ? $"★ {node.Heading.Title}" : node.Heading.Title;
            node.FavoriteAction.IsEnabled = _sectionFavoritesLoaded && !IsQuickStartDocument(path);
            node.FavoriteAction.SetResourceReference(MenuItem.HeaderProperty, isFavorite ? "UiRemoveSectionFavorite" : "UiAddSectionFavorite");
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

            _tocTree.SelectedItem = target;
            if (_tocTree.IsVisible)
            {
                target?.BringIntoView();
            }
        }

        private void OnOutlineBranchChangedActioned(object? sender, RoutedEventArgs eventArgs)
        {
            if (ReferenceEquals(sender, eventArgs.Source) && _readyPage is not null && _activeDocumentTab is { } tab)
            {
                UpdateOutlineSelection(tab.Position);
            }
        }

        private async void OnTocMouseUpActioned(object? sender, PointerReleasedEventArgs eventArgs)
        {
            if (eventArgs.InitialPressMouseButton == MouseButton.Right)
            {
                return;
            }

            for (var element = eventArgs.Source as Visual; element is not null; element = GetHitParent(element))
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

        private static Visual? GetHitParent(Visual element)
        {
            return element.GetVisualParent();
        }

        private async void OnTocKeyDownActioned(object? sender, KeyEventArgs eventArgs)
        {
            if (eventArgs.Key == Key.Enter && _tocTree.SelectedItem is TreeViewItem { Tag: TocItem heading })
            {
                eventArgs.Handled = true;
                await JumpToHeading_async(heading.Anchor);
            }
        }
    }
}
