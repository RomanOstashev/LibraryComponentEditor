using System;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class ModelingPalette : UserControl
    {
        internal event Action BlockRequested;
        internal event Action FitRequested;

        public ModelingPalette()
        {
            InitializeComponent();
        }

        private void RequestBlock(object sender, RoutedEventArgs args)
        {
            BlockRequested?.Invoke();
        }

        private void RequestFit(object sender, RoutedEventArgs args) => FitRequested?.Invoke();

        internal void SetCanFit(bool canFit) => FitModelButton.IsEnabled = canFit;
    }
}
