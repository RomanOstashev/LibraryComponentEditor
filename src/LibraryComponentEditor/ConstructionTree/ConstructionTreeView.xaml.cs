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

        private ConstructionRow SelectedRow => SelectedItem as ConstructionRow;
        internal Guid? SelectedNodeId => SelectedRow?.EditorTargetId.HasValue == true ? null : SelectedRow?.Node?.Id;
        internal Guid? SelectedEditorNodeId => SelectedRow?.EditorTargetId ?? SelectedNodeId;
        internal string SelectedPortRootName => SelectedRow?.Icon == "Port" ? SelectedRow.PortName : null;
        internal string SelectedPortName => SelectedRow?.PortName;
        internal bool SelectedPlacement => SelectedRow?.OpensPlacement == true;
        internal bool IsTemplateSelected => ReferenceEquals(SelectedItem, TemplateRoot);
        internal event Action SelectionRequested;

        public ConstructionTreeView()
        {
            InitializeComponent();
        }

        internal void ShowModel(ConstructionModel model, IEnumerable<ConstructionRow> ports)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));

            var selected = SelectedRow;
            Guid? selection = SelectedEditorNodeId;
            bool templateSelected = IsTemplateSelected;
            _restoringSelection = true;
            try
            {
                // Show the source order; evaluation still uses the dependency order.
                var rows = ConstructionRow.CreateRoots(model).Concat(ports).ToArray();
                var selectedPath = new List<ConstructionRow>();
                RestoreRows(TemplateRoot.Items.Cast<ConstructionRow>(), rows, selected, selectedPath);
                TemplateRoot.ItemsSource = rows;
                TemplateRoot.Visibility = Visibility.Visible;
                if (selectedPath.Count > 0)
                    SelectPath(selectedPath);
                else
                    SelectRow(selection, templateSelected || selected?.PortName != null);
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

        internal void RestorePortSelection(string name)
        {
            var row = name == null ? null : TemplateRoot.Items.Cast<ConstructionRow>().FirstOrDefault(candidate => candidate.PortName == name);
            _restoringSelection = true;
            try
            {
                if (row != null)
                    SelectPath(new[] { row });
                else
                    SelectRow(null, templateSelected: true);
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
                SelectPath(FindRowPath(TemplateRoot.Items.Cast<ConstructionRow>(), id.Value));
            }
            else if (templateSelected && TemplateRoot.Visibility == Visibility.Visible)
            {
                TemplateRoot.IsSelected = true;
            }
        }

        private void SelectPath(IReadOnlyList<ConstructionRow> path)
        {
            var parent = TemplateRoot;
            foreach (var row in path)
            {
                parent.SetCurrentValue(TreeViewItem.IsExpandedProperty, true);
                UpdateLayout();
                if (!(parent.ItemContainerGenerator.ContainerFromItem(row) is TreeViewItem child))
                    return;
                parent = child;
            }
            if (path.Count > 0)
                parent.IsSelected = true;
        }

        private static void RestoreRows(IEnumerable<ConstructionRow> previous, IEnumerable<ConstructionRow> current,
            ConstructionRow selected, List<ConstructionRow> selectedPath)
        {
            var byKey = previous.GroupBy(row => row.StateKey)
                .ToDictionary(group => group.Key, group => new Queue<ConstructionRow>(group));
            foreach (var row in current)
            {
                if (!byKey.TryGetValue(row.StateKey, out var matches) || matches.Count == 0)
                    continue;
                var old = matches.Dequeue();
                row.IsExpanded = old.IsExpanded;
                int count = selectedPath.Count;
                if (ReferenceEquals(old, selected))
                    selectedPath.Add(row);
                else if (old.Inputs.Count > 0 && row.Inputs.Count > 0)
                {
                    RestoreRows(old.Inputs, row.Inputs, selected, selectedPath);
                    if (selectedPath.Count > count)
                        selectedPath.Insert(count, row);
                }
            }
        }

        private static ConstructionRow[] FindRowPath(IEnumerable<ConstructionRow> rows, Guid id)
        {
            var direct = rows.FirstOrDefault(row => row.EditorTargetId == null && row.Node?.Id == id);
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
