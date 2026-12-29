using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LibraryComponentEditor.UI;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class ModelingPalette : UserControl
    {
        internal event Action<string> PrimitiveRequested;
        internal event Action<string> SolidActionRequested;
        internal event Action PortRequested;
        internal event Action ReversePortAxisRequested;

        private readonly ButtonShortcuts _shortcuts = new ButtonShortcuts();

        public ModelingPalette()
        {
            InitializeComponent();
            const ModifierKeys create = ModifierKeys.Control | ModifierKeys.Shift;
            _shortcuts.Register(CreateBlockButton, Key.B, create);
            _shortcuts.Register(CreateCylinderButton, Key.C, create);
            _shortcuts.Register(CreateSphereButton, Key.S, create);
            _shortcuts.Register(CreateConeButton, Key.N, create);
            _shortcuts.Register(CreatePyramidButton, Key.P, create);
            _shortcuts.Register(CreatePrismButton, Key.R, create);
            _shortcuts.Register(PlacePortButton, Key.T, create);
            _shortcuts.Register(CreatePlacementButton, Key.M, create);

            _shortcuts.Register(ShiftButton, Key.M, ModifierKeys.Shift);
            _shortcuts.Register(RotateButton, Key.R, ModifierKeys.Shift);
            _shortcuts.Register(CloneButton, Key.C, ModifierKeys.Shift);
            _shortcuts.Register(ScaleButton, Key.S, ModifierKeys.Shift);
            _shortcuts.Register(TransformButton, Key.T, ModifierKeys.Shift);
            _shortcuts.Register(TangentEdgesButton, Key.E, ModifierKeys.Shift);
            _shortcuts.Register(ReversePortAxisButton, Key.I, ModifierKeys.Shift);

            _shortcuts.Register(SubtractButton, Key.S, ModifierKeys.Alt);
            _shortcuts.Register(UniteButton, Key.U, ModifierKeys.Alt);
            _shortcuts.Register(IntersectButton, Key.I, ModifierKeys.Alt);
        }

        internal bool TryHandleShortcut(Key key, ModifierKeys modifiers, bool repeat) =>
            _shortcuts.TryExecute(key, modifiers, repeat);

        internal void SetContextActions(bool solid, bool port, bool shift, bool rotate, bool clone, bool reverse,
            (bool Visible, bool Enabled) scale,
            (bool Visible, bool Enabled) transform,
            (bool Visible, bool Enabled) subtraction, (bool Visible, bool Enabled) union,
            (bool Visible, bool Enabled) intersection)
        {
            SetAction(ShiftButton, solid, shift);
            SetAction(RotateButton, solid, rotate);
            SetAction(CloneButton, solid, clone);
            SetAction(ScaleButton, scale.Visible, scale.Enabled);
            SetAction(TransformButton, transform.Visible, transform.Enabled);
            SetAction(ReversePortAxisButton, port, reverse);
            SetAction(SubtractButton, subtraction.Visible, subtraction.Enabled);
            SetAction(UniteButton, union.Visible, union.Enabled);
            SetAction(IntersectButton, intersection.Visible, intersection.Enabled);
            ActionsFrame.Visibility = solid || port || subtraction.Visible || union.Visible || intersection.Visible
                ? Visibility.Visible : Visibility.Collapsed;
        }

        internal void SetTangentEdgesAction(bool visible, bool enabled, bool show)
        {
            SetAction(TangentEdgesButton, visible, enabled);
            string caption = show ? "Скрыть касательные рёбра" : "Показать касательные рёбра";
            _shortcuts.SetCaption(TangentEdgesButton, caption);
            System.Windows.Automation.AutomationProperties.SetName(TangentEdgesButton, caption);
        }

        internal void SetPortAction(bool enabled) => PlacePortButton.IsEnabled = enabled;

        private static void SetAction(Button button, bool visible, bool enabled)
        {
            button.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            button.IsEnabled = visible && enabled;
        }

        private void RequestReversePortAxis(object sender, RoutedEventArgs args) => ReversePortAxisRequested?.Invoke();

        private void RequestPort(object sender, RoutedEventArgs args) => PortRequested?.Invoke();

        private void RequestSolidAction(object sender, RoutedEventArgs args) =>
            SolidActionRequested?.Invoke((string)((Button)sender).Tag);

        private void RequestPrimitive(object sender, RoutedEventArgs args) =>
            PrimitiveRequested?.Invoke((string)((Button)sender).Tag);
    }
}
