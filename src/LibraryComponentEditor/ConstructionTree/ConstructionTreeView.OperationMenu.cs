using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.UI;

namespace LibraryComponentEditor.ConstructionTree
{
    public partial class ConstructionTreeView
    {
        private ConstructionRow _pressedOperation;
        private ContextMenu _operationMenu;

        internal Func<Guid, bool> OperationCancellationAvailable { get; set; }
        internal event Action<Guid> OperationCancellationRequested;
        internal event Action OperationMenuGestureEnded;
        internal bool IsOperationMenuOpeningOrOpen => _pressedOperation != null || _operationMenu?.IsOpen == true;

        internal bool IsOperationMenuInputSurface(DependencyObject target) => BooleanRowAt(target) != null;

        internal bool IsOperationMenuHit(DependencyObject target) => _operationMenu != null &&
            Ancestors(target).Any(element => ReferenceEquals(element, _operationMenu));

        private ConstructionRow BooleanRowAt(DependencyObject target)
        {
            if (IsVisibilityControl(target))
                return null;
            var row = Ancestors(target).OfType<FrameworkElement>()
                .FirstOrDefault(element => element.Name == "RowSurface")?.DataContext as ConstructionRow;
            return row != null && (row.IsConstruction || row.IsOperandLink) &&
                LuaPrimitiveSignatures.IsBoolean(row.Node?.Operation) && EnumerateRows(false).Contains(row) ? row : null;
        }

        protected override void OnPreviewMouseDown(MouseButtonEventArgs args)
        {
            base.OnPreviewMouseDown(args);
            if (args.ChangedButton != MouseButton.Right ||
                (_pressedOperation = BooleanRowAt(args.OriginalSource as DependencyObject)) == null)
                return;
            // Do not change the tree selection just because the user opens a menu.
            // Capture an actual right-click until release, even if the pointer leaves the tree.
            args.Handled = true;
            if (Mouse.RightButton == MouseButtonState.Pressed)
                Mouse.Capture(this, CaptureMode.SubTree);
        }

        protected override void OnPreviewMouseUp(MouseButtonEventArgs args)
        {
            base.OnPreviewMouseUp(args);
            if (args.ChangedButton != MouseButton.Right || _pressedOperation == null)
                return;
            args.Handled = true;
            var row = _pressedOperation;
            _pressedOperation = null;
            if (Mouse.Captured == this)
                Mouse.Capture(null);
            if (!ReferenceEquals(BooleanRowAt(args.OriginalSource as DependencyObject), row))
            {
                OperationMenuGestureEnded?.Invoke();
                return;
            }
            ShowOperationMenu(row);
        }

        protected override void OnLostMouseCapture(MouseEventArgs args)
        {
            base.OnLostMouseCapture(args);
            if (_pressedOperation == null || Mouse.Captured == this)
                return;
            _pressedOperation = null;
            OperationMenuGestureEnded?.Invoke();
        }

        private ContextMenu ShowOperationMenu(ConstructionRow row)
        {
            var menu = ContextCommandMenu.AtMouse(this);
            Guid id = row.Node.Id;
            var item = new MenuItem
            {
                Header = "Отменить операцию",
                Style = (Style)FindResource("LceContextCommand"),
                IsEnabled = OperationCancellationAvailable?.Invoke(id) == true
            };
            item.Click += (sender, args) =>
            {
                // A stale menu must not act on a different revision or template.
                if (EnumerateRows(false).Contains(row) && OperationCancellationAvailable?.Invoke(id) == true)
                    OperationCancellationRequested?.Invoke(id);
            };
            menu.Items.Add(item);
            _operationMenu = menu;
            menu.Closed += (sender, args) =>
            {
                if (ReferenceEquals(_operationMenu, menu))
                {
                    _operationMenu = null;
                    OperationMenuGestureEnded?.Invoke();
                }
            };
            menu.IsOpen = true;
            return menu;
        }
    }
}
