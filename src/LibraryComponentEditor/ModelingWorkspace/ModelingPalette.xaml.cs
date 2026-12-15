using System;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class ModelingPalette : UserControl
    {
        internal event Action<string> PrimitiveRequested;

        public ModelingPalette()
        {
            InitializeComponent();
        }

        private void RequestBlock(object sender, RoutedEventArgs args) => PrimitiveRequested?.Invoke(LuaPrimitiveSignatures.BlockOperation);

        private void RequestCylinder(object sender, RoutedEventArgs args) => PrimitiveRequested?.Invoke(LuaPrimitiveSignatures.CylinderOperation);
    }
}
