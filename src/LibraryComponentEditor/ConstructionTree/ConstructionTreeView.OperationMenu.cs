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
        private Guid? _pressedOperation;
        private ContextMenu _operationMenu;

        // The editor captures the semantic target and source revision, not this transient row.
        internal Func<Guid, Action> PrepareOperationCancellation { get; set; }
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
                (_pressedOperation = BooleanRowAt(args.OriginalSource as DependencyObject)?.Node.Id) == null)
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
            Guid id = _pressedOperation.Value;
            _pressedOperation = null;
            if (Mouse.Captured == this)
                Mouse.Capture(null);
            if (BooleanRowAt(args.OriginalSource as DependencyObject)?.Node.Id != id)
            {
                OperationMenuGestureEnded?.Invoke();
                return;
            }
            ShowOperationMenu(id);
        }

        protected override void OnLostMouseCapture(MouseEventArgs args)
        {
            base.OnLostMouseCapture(args);
            if (_pressedOperation == null || Mouse.Captured == this)
                return;
            _pressedOperation = null;
            OperationMenuGestureEnded?.Invoke();
        }

        private ContextMenu ShowOperationMenu(Guid id)
        {
            var menu = ContextCommandMenu.AtMouse(this);
            var cancel = PrepareOperationCancellation?.Invoke(id);
            var item = new MenuItem
            {
                Header = "Отменить операцию",
                Style = (Style)FindResource("LceContextCommand"),
                IsEnabled = cancel != null
            };
            item.Click += (sender, args) => cancel?.Invoke();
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
