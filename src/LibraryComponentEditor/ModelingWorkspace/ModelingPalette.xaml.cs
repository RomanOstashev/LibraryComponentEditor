using System;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class ModelingPalette : UserControl
    {
        internal event Action<string> PrimitiveRequested;
        internal event Action<string> SolidActionRequested;
        internal event Action BoundsRequested;
        internal event Action PortRequested;
        internal event Action ReversePortAxisRequested;

        public ModelingPalette()
        {
            InitializeComponent();
        }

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
            TangentEdgesButton.ToolTip = caption;
            System.Windows.Automation.AutomationProperties.SetName(TangentEdgesButton, caption);
        }

        internal void SetBoundsAction(bool visible, bool enabled, bool active)
        {
            SetAction(BodyBoundsButton, visible, enabled);
            BodyBoundsButton.ToolTip = active ? "Скрыть габариты тела" : "Показать габариты тела";
        }

        internal bool IsBoundsControl(DependencyObject target) =>
            ReferenceEquals(target, BodyBoundsButton) || target is System.Windows.Media.Visual && BodyBoundsButton.IsAncestorOf(target);

        private void RequestBounds(object sender, RoutedEventArgs args) => BoundsRequested?.Invoke();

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
