using System;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class ModelingPalette : UserControl
    {
        internal event Action<string> PrimitiveRequested;
        internal event Action<string> SolidActionRequested;
        internal event Action PortRequested;
        internal event Action ReversePortAxisRequested;

        public ModelingPalette()
        {
            InitializeComponent();
        }

        internal void SetSolidActions(bool visible, bool shift, bool rotate, bool clone)
        {
            SetAction(ShiftButton, visible, shift);
            SetAction(RotateButton, visible, rotate);
            SetAction(CloneButton, visible, clone);
            UpdateActionsFrame();
        }

        internal void SetPortAction(bool enabled) => PlacePortButton.IsEnabled = enabled;

        internal void SetPortAxisAction(bool visible, bool enabled)
        {
            SetAction(ReversePortAxisButton, visible, enabled);
            UpdateActionsFrame();
        }

        private static void SetAction(Button button, bool visible, bool enabled)
        {
            button.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            button.IsEnabled = visible && enabled;
        }

        private void UpdateActionsFrame() =>
            ActionsFrame.Visibility = ShiftButton.Visibility == Visibility.Visible ||
                ReversePortAxisButton.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;

        private void RequestReversePortAxis(object sender, RoutedEventArgs args) => ReversePortAxisRequested?.Invoke();

        private void RequestPort(object sender, RoutedEventArgs args) => PortRequested?.Invoke();

        private void RequestSolidAction(object sender, RoutedEventArgs args) =>
            SolidActionRequested?.Invoke((string)((Button)sender).Tag);

        private void RequestBlock(object sender, RoutedEventArgs args) => PrimitiveRequested?.Invoke(LuaPrimitiveSignatures.BlockOperation);

        private void RequestCylinder(object sender, RoutedEventArgs args) => PrimitiveRequested?.Invoke(LuaPrimitiveSignatures.CylinderOperation);
    }
}
