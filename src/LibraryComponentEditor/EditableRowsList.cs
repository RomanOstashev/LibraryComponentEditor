using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LibraryComponentEditor
{
    public sealed class EditableRowsList : ListBox
    {
        public EditableRowsList()
        {
            AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnRowFocus), true);
        }

        protected override void OnPreviewMouseDown(MouseButtonEventArgs args)
        {
            base.OnPreviewMouseDown(args);
            if (args.ChangedButton == MouseButton.Left)
                SelectRow(args.OriginalSource as DependencyObject);
        }

        private void OnRowFocus(object sender, KeyboardFocusChangedEventArgs args)
        {
            SelectRow(args.NewFocus as DependencyObject);
        }

        private void SelectRow(DependencyObject source)
        {
            if (source != null && ContainerFromElement(this, source) is ListBoxItem row)
                row.IsSelected = true;
        }
    }
}
