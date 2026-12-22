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

        internal void SetSolidActions(bool shift, bool rotate, bool clone)
        {
            ShiftButton.IsEnabled = shift;
            RotateButton.IsEnabled = rotate;
            CloneButton.IsEnabled = clone;
        }

        internal void SetPortAction(bool enabled) => PlacePortButton.IsEnabled = enabled;

        internal void SetPortAxisAction(bool enabled) => ReversePortAxisButton.IsEnabled = enabled;

        private void RequestReversePortAxis(object sender, RoutedEventArgs args) => ReversePortAxisRequested?.Invoke();

        private void RequestPort(object sender, RoutedEventArgs args) => PortRequested?.Invoke();

        private void RequestSolidAction(object sender, RoutedEventArgs args) =>
            SolidActionRequested?.Invoke((string)((Button)sender).Tag);

        private void RequestBlock(object sender, RoutedEventArgs args) => PrimitiveRequested?.Invoke(LuaPrimitiveSignatures.BlockOperation);

        private void RequestCylinder(object sender, RoutedEventArgs args) => PrimitiveRequested?.Invoke(LuaPrimitiveSignatures.CylinderOperation);
    }
}
