using System.Windows;

namespace LibraryComponentEditor
{
    public partial class ConfirmationWindow : Window
    {
        private ConfirmationWindow(string title, string message, string action)
        {
            InitializeComponent();
            Title = title;
            MessageText.Text = message;
            ConfirmButton.Content = action;
        }

        internal static bool Confirm(DependencyObject owner, string title, string message, string action)
        {
            var dialog = new ConfirmationWindow(title, message, action) { Owner = owner as Window ?? GetWindow(owner) };
            return dialog.ShowDialog() == true;
        }

        private void Accept(object sender, RoutedEventArgs args)
        {
            DialogResult = true;
        }
    }
}
