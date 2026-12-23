using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace LibraryComponentEditor.ConstructionTree
{
    public partial class ConstructionTreeView : TreeView
    {
        private bool _restoringSelection;

        private ConstructionRow SelectedRow => _selectedRows.Count == 1 ? _selectedRows.First() : null;
        internal Guid? SelectedNodeId => SelectedRow?.EditorTargetId.HasValue == true ? null : SelectedRow?.Node?.Id;
        internal Guid? SelectedEditorNodeId => SelectedRow?.EditorTargetId ?? SelectedNodeId;
        internal string SelectedPortRootName => SelectedRow?.PortRootName;
        internal string SelectedPortName => SelectedRow?.PortName;
        internal bool SelectedPlacement => SelectedRow?.OpensPlacement == true;
        internal bool HasNoSelection => _selectedRows.Count == 0;
        internal event Action SelectionRequested;
        internal event Action<ConstructionRow> VisibilityRequested;

        private void ToggleRowVisibility(object sender, RoutedEventArgs args)
        {
            if (((FrameworkElement)sender).DataContext is ConstructionRow row)
            {
                args.Handled = true;
                VisibilityRequested?.Invoke(row);
            }
        }

        public ConstructionTreeView()
        {
            InitializeComponent();
        }

        internal void ShowModel(ConstructionModel model, IEnumerable<ConstructionRow> ports)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));

            var selected = SelectedItem as ConstructionRow;
            Guid? selection = SelectedEditorNodeId;
            _restoringSelection = true;
            try
            {
                // Show the source order; evaluation still uses the dependency order.
                var rows = ConstructionRow.CreateRoots(model).Concat(ports).ToArray();
                var selectedPath = new List<ConstructionRow>();
                AssignRowDepths(rows);
                var previous = Items.Cast<ConstructionRow>().ToArray();
                var canonical = WalkRows(previous, false).Where(row => row.IsConstruction)
                    .ToDictionary(row => row.Node.Id);
                var matched = new HashSet<ConstructionRow>();
                RestoreRows(previous, rows, selected, selectedPath, canonical, matched);
                // A reference can become the canonical branch after a consumer is removed.
                // Preserve the model selection, not the old WPF row, when its path disappears.
                foreach (var old in _selectedRows.Where(row => row.IsOperandLink && !matched.Contains(row)))
                {
                    var path = FindRowPath(rows, old.Node.Id);
                    if (path.Length == 0)
                        continue;
                    path.Last().IsSelectedInSet = true;
                    if (ReferenceEquals(old, selected) && selectedPath.Count == 0)
                        selectedPath.AddRange(path);
                }
                ClearSelection();
                ItemsSource = rows;
                if (selectedPath.Count > 0)
                    SelectPath(selectedPath);
                else
                    SelectRow(selection);
                var restored = EnumerateRows(false).Where(row => row.IsSelectedInSet).ToArray();
                if (restored.Length != 0)
                {
                    if (SelectedItem == null)
                        SelectPath(FindPath(Items.Cast<ConstructionRow>(), restored[0]));
                    SetSelectedRows(restored);
                    _rangeAnchor = SelectedItem as ConstructionRow;
                }
                else
                    SyncSingleSelection();
            }
            finally
            {
                _restoringSelection = false;
            }
        }

        internal void RestoreSelection(Guid? id, bool clearSelection = false)
        {
            _restoringSelection = true;
            try
            {
                if (id.HasValue || clearSelection)
                {
                    SelectRow(id);
                    SyncSingleSelection();
                }
            }
            finally
            {
                _restoringSelection = false;
            }
        }

        internal void RestorePortSelection(string name)
        {
            var row = name == null ? null : Items.Cast<ConstructionRow>().FirstOrDefault(candidate => candidate.PortRootName == name);
            _restoringSelection = true;
            try
            {
                if (row != null)
                    SelectPath(new[] { row });
                else
                    ClearSelection();
                SyncSingleSelection();
            }
            finally
            {
                _restoringSelection = false;
            }
        }

        private void SelectRow(Guid? id)
        {
            if (id.HasValue && SelectedItem is ConstructionRow row && row.EditorTargetId == null && row.Node?.Id == id)
                return;
            var path = id.HasValue ? FindRowPath(Items.Cast<ConstructionRow>(), id.Value)
                : Array.Empty<ConstructionRow>();
            if (path.Length == 0)
                ClearSelection();
            else
                SelectPath(path);
        }

        internal void ClearSelection()
        {
            if (SelectedItem != null)
                FindNativeContainer(SelectedItem as ConstructionRow)?.SetCurrentValue(TreeViewItem.IsSelectedProperty, false);
            else if (!_restoringSelection && !_changingSelection && _selectedRows.Count != 0)
            {
                SyncSingleSelection();
                SelectionRequested?.Invoke();
            }
        }

        private TreeViewItem FindNativeContainer(ConstructionRow target)
        {
            if (target == null)
                return null;
            ItemsControl container = this;
            foreach (var row in FindPath(Items.Cast<ConstructionRow>(), target))
            {
                container = container.ItemContainerGenerator.ContainerFromItem(row) as TreeViewItem;
                if (container == null)
                    return null;
            }
            return container as TreeViewItem;
        }

        private void SelectPath(IReadOnlyList<ConstructionRow> path)
        {
            ItemsControl parent = this;
            TreeViewItem selected = null;
            foreach (var row in path)
            {
                if (parent is TreeViewItem item)
                    item.SetCurrentValue(TreeViewItem.IsExpandedProperty, true);
                UpdateLayout();
                if (!(parent.ItemContainerGenerator.ContainerFromItem(row) is TreeViewItem child))
                    return;
                parent = selected = child;
            }
            if (selected != null)
                selected.IsSelected = true;
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs args)
        {
            base.OnPreviewMouseLeftButtonDown(args);
            var target = args.OriginalSource as DependencyObject;
            foreach (var element in Ancestors(target))
            {
                if (element is TreeViewItem || element is ScrollBar)
                    return;
                if (ReferenceEquals(element, this))
                {
                    // Blank tree space clears selection; pinned headers still act as their actual rows.
                    if (!IsStickyHeaderHit(target))
                        ClearSelection();
                    return;
                }
            }
        }

        private static IEnumerable<DependencyObject> Ancestors(DependencyObject target)
        {
            for (var element = target; element != null;)
            {
                yield return element;
                element = element is FrameworkContentElement content ? content.Parent
                    : element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
            }
        }

        private static void RestoreRows(IEnumerable<ConstructionRow> previous, IEnumerable<ConstructionRow> current,
            ConstructionRow selected, List<ConstructionRow> selectedPath,
            IReadOnlyDictionary<Guid, ConstructionRow> canonical, ISet<ConstructionRow> matched)
        {
            var byKey = previous.GroupBy(row => row.StateKey)
                .ToDictionary(group => group.Key, group => new Queue<ConstructionRow>(group));
            foreach (var row in current)
            {
                ConstructionRow old = null;
                if (byKey.TryGetValue(row.StateKey, out var matches) && matches.Count != 0)
                    old = matches.Dequeue();
                else if (row.IsConstruction)
                    canonical.TryGetValue(row.Node.Id, out old);
                if (old != null)
                {
                    matched.Add(old);
                    row.IsExpanded = old.IsExpanded;
                    row.IsSelectedInSet = old.IsSelectedInSet;
                }
                int count = selectedPath.Count;
                RestoreRows(old?.Inputs ?? Array.Empty<ConstructionRow>(), row.Inputs,
                    selected, selectedPath, canonical, matched);
                if ((old != null && ReferenceEquals(old, selected)) || selectedPath.Count > count)
                    selectedPath.Insert(count, row);
            }
        }

        private static ConstructionRow[] FindRowPath(IEnumerable<ConstructionRow> rows, Guid id)
        {
            var direct = rows.FirstOrDefault(row => row.EditorTargetId == null && row.Node?.Id == id
                && (row.IsConstruction || row.Node.DeclaredParameter != null));
            if (direct != null)
                return new[] { direct };

            foreach (var row in rows)
            {
                // Canonical Boolean operands and transformations are real construction rows.
                // Do not descend into parameter or shared operand references.
                if (!row.IsConstruction && !(row.Icon == "ParameterDeclaration" && row.Node == null))
                    continue;
                var children = row.Icon == "ParameterDeclaration" && row.Node == null ? row.Inputs
                    : row.Inputs.Where(child => child.IsConstruction);
                var path = FindRowPath(children, id);
                if (path.Length > 0)
                    return new[] { row }.Concat(path).ToArray();
            }
            return Array.Empty<ConstructionRow>();
        }

        private bool IsNativeCollapseSelection(object previous, object current)
        {
            if (!(previous is ConstructionRow old) || !(current is ConstructionRow ancestor)
                || FindPath(ancestor.Inputs, old).Length == 0)
                return false;
            return FindNativeContainer(ancestor)?.IsExpanded == false;
        }

        protected override void OnSelectedItemChanged(RoutedPropertyChangedEventArgs<object> args)
        {
            base.OnSelectedItemChanged(args);
            if (!_restoringSelection && !_changingSelection && !IsNativeCollapseSelection(args.OldValue, args.NewValue))
            {
                SyncSingleSelection();
                SelectionRequested?.Invoke();
            }
        }

    }
}
