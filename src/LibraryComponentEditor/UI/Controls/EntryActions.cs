using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor
{
    public sealed class EntryActions : Control
    {
        public const double ButtonWidth = 30;

        public event RoutedEventHandler AddItem;
        public event RoutedEventHandler CopyItem;
        public event RoutedEventHandler EditItem;
        public event RoutedEventHandler DeleteItem;

        public EntryActions()
        {
            AddHandler(Button.ClickEvent, new RoutedEventHandler(OnActionClick));
        }

        private void OnActionClick(object sender, RoutedEventArgs args)
        {
            if (!(args.OriginalSource is Button button) || button.TemplatedParent != this)
                return;

            switch ((string)button.Tag)
            {
                case "Add": AddItem?.Invoke(this, args); break;
                case "Copy": CopyItem?.Invoke(this, args); break;
                case "Edit": EditItem?.Invoke(this, args); break;
                case "Delete": DeleteItem?.Invoke(this, args); break;
            }
        }
    }
}
