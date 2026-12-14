using System;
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
                var row = TemplateRoot.Items.Cast<ConstructionRow>().FirstOrDefault(candidate => candidate.Node?.Id == id);
                if (row != null)
                    SelectContainer(TemplateRoot, row);
                else
                    RestoreDeclarationSelection(id.Value);
            }
            else if (templateSelected && TemplateRoot.Visibility == Visibility.Visible)
            {
                TemplateRoot.IsSelected = true;
            }
        }

        private void RestoreDeclarationSelection(Guid id)
        {
            var group = TemplateRoot.Items.Cast<ConstructionRow>().FirstOrDefault(row => row.Icon == "ParameterDeclaration");
            var declaration = group?.Inputs.FirstOrDefault(row => row.Node?.Id == id);
            if (declaration == null)
                return;
            UpdateLayout();
            if (TemplateRoot.ItemContainerGenerator.ContainerFromItem(group) is TreeViewItem parent)
            {
                parent.IsExpanded = true;
                SelectContainer(parent, declaration);
            }
        }

        private void SelectContainer(TreeViewItem parent, ConstructionRow row)
        {
            UpdateLayout();
            if (parent.ItemContainerGenerator.ContainerFromItem(row) is TreeViewItem item)
                item.IsSelected = true;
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
