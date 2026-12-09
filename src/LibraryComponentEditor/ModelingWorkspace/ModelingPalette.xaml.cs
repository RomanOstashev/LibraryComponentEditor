using System;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class ModelingPalette : UserControl
    {
        internal event Action PreviewRequested;

        public ModelingPalette()
        {
            InitializeComponent();
        }

        private void OpenPreview(object sender, RoutedEventArgs args)
        {
            PreviewRequested?.Invoke();
        }
    }
}
