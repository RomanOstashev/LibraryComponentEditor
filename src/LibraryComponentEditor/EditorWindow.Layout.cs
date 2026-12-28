using System;
using System.Linq;
using System.Windows;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private void InspectorTabsLoaded(object sender, RoutedEventArgs args)
        {
            InspectorTabs.ApplyTemplate();
            if (!(InspectorTabs.Template.FindName("TabHeaders", InspectorTabs) is FrameworkElement headers))
                return;

            headers.SizeChanged -= InspectorHeadersSizeChanged;
            headers.SizeChanged += InspectorHeadersSizeChanged;
            FitInspectorColumn(headers.ActualWidth);
        }

        private void InspectorHeadersSizeChanged(object sender, SizeChangedEventArgs args) =>
            FitInspectorColumn(args.NewSize.Width);

        private void FitInspectorColumn(double headerWidth)
        {
            Thickness border = InspectorTabs.BorderThickness;
            double contentWidth = Math.Max(Math.Ceiling(headerWidth), ParameterLists.MinWidth);
            InspectorColumn.MinWidth = contentWidth + border.Left + border.Right;
            FitEditorMinimumWidth();
        }

        private void SourcesPaneLoaded(object sender, RoutedEventArgs args)
        {
            SourcesPane.ApplyTemplate();
            if (!(SourcesPane.Template.FindName("TabHeaders", SourcesPane) is FrameworkElement headers))
                return;

            headers.SizeChanged -= SourceHeadersSizeChanged;
            headers.SizeChanged += SourceHeadersSizeChanged;
            FitSourceColumn(headers.ActualWidth);
        }

        private void SourceHeadersSizeChanged(object sender, SizeChangedEventArgs args) =>
            FitSourceColumn(args.NewSize.Width);

        private void FitSourceColumn(double headerWidth)
        {
            // Reserve room for all three source tabs and both toolbar buttons, even with an unsaved draft.
            double toolbarWidth = MainToolbar.Children.Count * EntryActions.ButtonWidth + 8;
            WorkspaceColumn.MinWidth = Math.Max(toolbarWidth, Math.Ceiling(headerWidth) + 2 * EntryActions.ButtonWidth + 3);
            FitEditorMinimumWidth();
        }

        private void FitEditorMinimumWidth()
        {
            if (WorkspaceLayout == null)
                return;
            double paneWidths = WorkspaceLayout.ColumnDefinitions.Sum(column =>
                column.Width.IsAbsolute ? column.Width.Value : column.MinWidth);
            double frameWidth = Math.Max(WorkspaceLayout.Margin.Left + WorkspaceLayout.Margin.Right,
                ActualWidth - WorkspaceLayout.ActualWidth);
            // Keep some room to adjust the splitters even at the minimum editor size.
            MinWidth = Math.Max(720, Math.Ceiling(paneWidths + frameWidth + 32));
        }
    }
}
