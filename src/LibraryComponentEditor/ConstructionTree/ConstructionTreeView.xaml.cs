using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LibraryComponentEditor.ConstructionTree
{
    public partial class ConstructionTreeView : TreeView
    {
        private bool _restoringSelection;

        internal Guid? SelectedNodeId => (SelectedItem as ConstructionRow)?.Node?.Id;
        internal bool IsTemplateSelected => ReferenceEquals(SelectedItem, TemplateRoot);
        internal event Action SelectionRequested;

        public ConstructionTreeView()
        {
            InitializeComponent();
        }

        internal void ShowModel(ConstructionModel model)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));

            Guid? selection = SelectedNodeId;
            bool templateSelected = IsTemplateSelected;
            _restoringSelection = true;
            try
            {
                // Show the source order; evaluation still uses the dependency order.
                TemplateRoot.ItemsSource = ConstructionRow.CreateRoots(model).ToArray();
                TemplateRoot.Visibility = Visibility.Visible;
                TemplateRoot.IsExpanded = true;
                SelectRow(selection, templateSelected);
            }
            finally
            {
                _restoringSelection = false;
            }
        }

        internal void RestoreSelection(Guid? id, bool templateSelected = false)
        {
            _restoringSelection = true;
            try
            {
                SelectRow(id, templateSelected);
            }
            finally
            {
                _restoringSelection = false;
            }
        }

        private void SelectRow(Guid? id, bool templateSelected)
        {
            if (id.HasValue)
            {
                if (SelectedNodeId == id)
                    return;
                var path = FindRowPath(TemplateRoot.Items.Cast<ConstructionRow>(), id.Value);
                var parent = TemplateRoot;
                foreach (var row in path)
                {
                    parent.IsExpanded = true;
                    UpdateLayout();
                    if (!(parent.ItemContainerGenerator.ContainerFromItem(row) is TreeViewItem child))
                        return;
                    parent = child;
                }
                if (path.Length > 0)
                    parent.IsSelected = true;
            }
            else if (templateSelected && TemplateRoot.Visibility == Visibility.Visible)
            {
                TemplateRoot.IsSelected = true;
            }
        }

        private static ConstructionRow[] FindRowPath(IEnumerable<ConstructionRow> rows, Guid id)
        {
            var direct = rows.FirstOrDefault(row => row.Node?.Id == id);
            if (direct != null)
                return new[] { direct };

            foreach (var row in rows)
            {
                // Traverse actual construction rows, skipping operand and parameter reference links.
                var children = row.Icon == "ParameterDeclaration" && row.Node == null ? row.Inputs
                    : row.Inputs.Where(child => child.Node != null && ConstructionModel.IsSolidAction(child.Node));
                var path = FindRowPath(children, id);
                if (path.Length > 0)
                    return new[] { row }.Concat(path).ToArray();
            }
            return Array.Empty<ConstructionRow>();
        }

        protected override void OnSelectedItemChanged(RoutedPropertyChangedEventArgs<object> args)
        {
            base.OnSelectedItemChanged(args);
            if (!_restoringSelection)
                SelectionRequested?.Invoke();
        }

        private void ActivateSelectedRow(object sender, MouseButtonEventArgs args)
        {
            if (((FrameworkElement)sender).DataContext is ConstructionRow row && ReferenceEquals(row, SelectedItem))
                SelectionRequested?.Invoke();
        }
    }
}
