using System.Windows;

namespace LibraryComponentEditor
{
    public partial class DeleteEntryWindow : Window
    {
        internal DeleteEntryWindow(string title, string message)
        {
            InitializeComponent();
            Title = title;
            MessageText.Text = message;
        }

        internal static bool Confirm(DependencyObject owner, string title, string message)
        {
            var dialog = new DeleteEntryWindow(title, message) { Owner = GetWindow(owner) };
            return dialog.ShowDialog() == true;
        }

        private void ConfirmDelete(object sender, RoutedEventArgs args)
        {
            DialogResult = true;
        }
    }
}
