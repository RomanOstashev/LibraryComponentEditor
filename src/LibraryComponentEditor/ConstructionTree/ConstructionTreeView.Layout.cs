using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace LibraryComponentEditor.ConstructionTree
{
    // Depth is constrained to caption space, never to the independent eye column.
    public sealed class ConstructionIndentConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            double depth = values[0] is int count ? count * 16.0 : 0;
            double width = values[1] is double actual ? actual : 0;
            return new Thickness(Math.Min(depth, Math.Max(0, width - 80)), 0, 0, 0);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    public partial class ConstructionTreeView
    {
        private ScrollViewer _treeScroll;
        private ItemsControl _stickyHeaders;
        private IReadOnlyList<ConstructionRow> _pinnedRows = Array.Empty<ConstructionRow>();

        public override void OnApplyTemplate()
        {
            LayoutUpdated -= RefreshStickyAncestors;
            if (_stickyHeaders != null)
                _stickyHeaders.PreviewMouseWheel -= ScrollPinnedRows;
            base.OnApplyTemplate();
            _treeScroll = GetTemplateChild("TreeScrollViewer") as ScrollViewer;
            _stickyHeaders = GetTemplateChild("StickyAncestorRows") as ItemsControl;
            _pinnedRows = Array.Empty<ConstructionRow>();
            if (_treeScroll != null && _stickyHeaders != null)
            {
                LayoutUpdated += RefreshStickyAncestors;
                _stickyHeaders.PreviewMouseWheel += ScrollPinnedRows;
            }
        }

        private void ScrollPinnedRows(object sender, MouseWheelEventArgs args)
        {
            // Sticky rows overlay the scroll viewer, so forward the wheel to its content.
            _treeScroll.ScrollToVerticalOffset(_treeScroll.VerticalOffset - args.Delta / 120.0 * 20 * SystemParameters.WheelScrollLines);
            args.Handled = true;
        }

        private static void AssignRowDepths(IEnumerable<ConstructionRow> rows, int depth = 0)
        {
            foreach (var row in rows)
            {
                row.Depth = depth;
                AssignRowDepths(row.Inputs, depth + 1);
            }
        }

        private bool IsStickyHeaderHit(DependencyObject target) =>
            _stickyHeaders != null && target != null && _stickyHeaders.IsAncestorOf(target);

        private void SelectLayoutHeaderRow(object sender, MouseButtonEventArgs args)
        {
            for (var element = args.OriginalSource as DependencyObject; element != null && !ReferenceEquals(element, sender);)
            {
                if (element is ToggleButton)
                    return;
                element = element is FrameworkContentElement content ? content.Parent
                    : element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
            }
            SelectHeaderRow(sender, args);
        }

        private void RefreshStickyAncestors(object sender, EventArgs args)
        {
            var next = new List<ConstructionRow>();
            if (_treeScroll.VerticalOffset > 0 && _treeScroll.ViewportHeight > 20)
            {
                var presenter = _treeScroll.Template?.FindName("PART_ScrollContentPresenter", _treeScroll) as FrameworkElement;
                if (presenter != null)
                    CollectStickyPath(this, presenter, next);

                // Keep at least one ordinary row visible even in a very short viewport.
                int limit = Math.Max(0, (int)(_treeScroll.ViewportHeight / 20) - 1);
                if (next.Count > limit)
                    next.RemoveRange(0, next.Count - limit);
            }

            if (_pinnedRows.SequenceEqual(next))
                return;
            _pinnedRows = next;
            _stickyHeaders.ItemsSource = next;
        }

        private static void CollectStickyPath(ItemsControl parent, FrameworkElement viewport, List<ConstructionRow> result)
        {
            foreach (var item in parent.Items)
            {
                if (!(item is ConstructionRow row) ||
                    !(parent.ItemContainerGenerator.ContainerFromItem(row) is TreeViewItem container) ||
                    !container.IsVisible || !container.IsExpanded)
                    continue;

                var top = container.TranslatePoint(new Point(), viewport).Y;
                // A sticky row is a scrolled-away header whose expanded subtree still intersects the viewport.
                if (top + 20 <= 0 && top + container.ActualHeight > 0)
                {
                    result.Add(row);
                    CollectStickyPath(container, viewport, result);
                    return;
                }
            }
        }
    }
}
