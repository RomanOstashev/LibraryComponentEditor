using System;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class ModelingPalette : UserControl
    {
        internal event Action BlockRequested;

        public ModelingPalette()
        {
            InitializeComponent();
        }

        private void RequestBlock(object sender, RoutedEventArgs args)
        {
            BlockRequested?.Invoke();
        }

    }
}
