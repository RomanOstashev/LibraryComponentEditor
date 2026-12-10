using System;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class ModelingPalette : UserControl
    {
        internal event Action BlockRequested;
        internal event Action RemovalRequested;
        internal event Action UndoRequested;

        public ModelingPalette()
        {
            InitializeComponent();
        }

        internal void SetActions(bool canRemove, bool canUndo)
        {
            RemoveConstructionButton.IsEnabled = canRemove;
            UndoModelingButton.IsEnabled = canUndo;
        }

        private void RequestBlock(object sender, RoutedEventArgs args) => BlockRequested?.Invoke();
        private void RequestRemoval(object sender, RoutedEventArgs args) => RemovalRequested?.Invoke();
        private void RequestUndo(object sender, RoutedEventArgs args) => UndoRequested?.Invoke();
    }
}
