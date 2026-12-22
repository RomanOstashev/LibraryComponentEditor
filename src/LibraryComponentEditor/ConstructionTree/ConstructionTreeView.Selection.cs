using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LibraryComponentEditor.ConstructionTree
{
    public partial class ConstructionTreeView
    {
        private readonly HashSet<ConstructionRow> _selectedRows = new HashSet<ConstructionRow>();
        private ConstructionRow _rangeAnchor;
        private bool _changingSelection;

        internal IReadOnlyCollection<ConstructionRow> SelectedRows => _selectedRows;
        internal bool HasMultipleSelection => _selectedRows.Count > 1;

        private void SetSelectedRows(IEnumerable<ConstructionRow> rows)
        {
            var next = new HashSet<ConstructionRow>(rows);
            foreach (var old in _selectedRows)
                if (!next.Contains(old))
                    old.IsSelectedInSet = false;
            _selectedRows.Clear();
            foreach (var row in next)
            {
                _selectedRows.Add(row);
                row.IsSelectedInSet = true;
            }
        }

        private void SyncSingleSelection()
        {
            if (_changingSelection)
                return;
            _rangeAnchor = SelectedItem as ConstructionRow;
            SetSelectedRows(_rangeAnchor == null ? Array.Empty<ConstructionRow>() : new[] { _rangeAnchor });
        }

        private IEnumerable<ConstructionRow> EnumerateRows(bool visibleOnly)
        {
            return Walk(Items.Cast<ConstructionRow>());
            IEnumerable<ConstructionRow> Walk(IEnumerable<ConstructionRow> rows)
            {
                foreach (var row in rows)
                {
                    yield return row;
                    if (!visibleOnly || row.IsExpanded)
                        foreach (var child in Walk(row.Inputs))
                            yield return child;
                }
            }
        }

        internal void ChooseRows(ConstructionRow row, ModifierKeys modifiers)
        {
            if (row == null)
                return;
            var selection = new HashSet<ConstructionRow>(_selectedRows);
            if (modifiers.HasFlag(ModifierKeys.Shift))
            {
                var visible = EnumerateRows(true).ToList();
                int from = visible.IndexOf(_rangeAnchor), to = visible.IndexOf(row);
                if (from < 0 || to < 0)
                    from = to;
                if (!modifiers.HasFlag(ModifierKeys.Control))
                    selection.Clear();
                if (from >= 0)
                    for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++)
                        selection.Add(visible[i]);
            }
            else if (modifiers.HasFlag(ModifierKeys.Control))
            {
                if (!selection.Add(row))
                    selection.Remove(row);
                _rangeAnchor = row;
            }
            else
            {
                selection.Clear();
                selection.Add(row);
                _rangeAnchor = row;
            }

            ReplaceSelection(selection, selection.Contains(row) ? row : selection.FirstOrDefault());
        }

        internal void SelectAllRows() => SelectRows(EnumerateRows(false));

        internal void SelectSceneRows(IEnumerable<Guid> bodyIds, IEnumerable<string> ports)
        {
            var ids = new HashSet<Guid>(bodyIds);
            var names = new HashSet<string>(ports, StringComparer.Ordinal);
            SelectRows(EnumerateRows(false).Where(row => row.IsConstruction && row.Node != null && ids.Contains(row.Node.Id)
                || row.PortRootName != null && names.Contains(row.PortRootName)));
        }

        private void SelectRows(IEnumerable<ConstructionRow> rows)
        {
            var selection = new HashSet<ConstructionRow>(rows);
            var primary = EnumerateRows(true).FirstOrDefault(selection.Contains) ?? selection.FirstOrDefault();
            _rangeAnchor = primary;
            ReplaceSelection(selection, primary);
        }

        private void ReplaceSelection(HashSet<ConstructionRow> selection, ConstructionRow primary)
        {
            _changingSelection = true;
            try
            {
                if (primary == null)
                    RestoreSelection(null, clearSelection: true);
                else
                    SelectPath(FindPath(Items.Cast<ConstructionRow>(), primary));
                SetSelectedRows(selection);
            }
            finally { _changingSelection = false; }
            SelectionRequested?.Invoke();
        }

        private static ConstructionRow[] FindPath(IEnumerable<ConstructionRow> rows, ConstructionRow wanted)
        {
            foreach (var row in rows)
            {
                if (ReferenceEquals(row, wanted))
                    return new[] { row };
                var children = FindPath(row.Inputs, wanted);
                if (children.Length != 0)
                    return new[] { row }.Concat(children).ToArray();
            }
            return Array.Empty<ConstructionRow>();
        }

        internal void ChooseSceneRow(Guid? id, string port, bool additive)
        {
            var row = port != null
                ? Items.Cast<ConstructionRow>().FirstOrDefault(candidate => candidate.PortRootName == port)
                : id.HasValue ? FindRowPath(Items.Cast<ConstructionRow>(), id.Value).LastOrDefault() : null;
            if (row != null)
                ChooseRows(row, additive ? ModifierKeys.Control : ModifierKeys.None);
            else if (!additive)
                ClearSelection();
        }

        internal bool IsVisibilityControl(DependencyObject target)
        {
            for (var element = target; element != null && !ReferenceEquals(element, this);)
            {
                if (element is Button button && button.Name == "VisibilityButton" && IsAncestorOf(button))
                    return true;
                element = element is FrameworkContentElement content ? content.Parent
                    : element is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(element)
                    : LogicalTreeHelper.GetParent(element);
            }
            return false;
        }

        private void SelectHeaderRow(object sender, MouseButtonEventArgs args)
        {
            // The eye is an independent presentation command, not a row selection.
            if (IsVisibilityControl(args.OriginalSource as DependencyObject))
                return;
            if (((FrameworkElement)sender).DataContext is ConstructionRow row)
            {
                args.Handled = true;
                ChooseRows(row, Keyboard.Modifiers);
                FindSelectedContainer(this)?.Focus();
            }
        }

        internal void SetExpansion(bool expand)
        {
            _changingSelection = true;
            try
            {
                foreach (var row in ExpansionScope().ToArray())
                    if (row.Inputs.Count > 0)
                        row.IsExpanded = expand;
            }
            finally { _changingSelection = false; }
        }

        private IEnumerable<ConstructionRow> ExpansionScope()
        {
            if (_selectedRows.Count == 0)
                return EnumerateRows(false);
            return Walk(_selectedRows).Distinct();
            IEnumerable<ConstructionRow> Walk(IEnumerable<ConstructionRow> rows)
            {
                foreach (var row in rows)
                {
                    yield return row;
                    foreach (var child in Walk(row.Inputs))
                        yield return child;
                }
            }
        }
    }
}
