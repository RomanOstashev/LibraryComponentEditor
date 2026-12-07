using System.Windows;

namespace LibraryComponentEditor
{
    internal enum ConfirmationChoice
    {
        Cancel,
        Confirm,
        Alternate
    }

    public partial class ConfirmationWindow : Window
    {
        private ConfirmationChoice _choice;

        private ConfirmationWindow(string title, string message, string action, string alternateAction)
        {
            InitializeComponent();
            Title = title;
            MessageText.Text = message;
            ConfirmButton.Content = action;
            if (alternateAction != null)
            {
                AlternateButton.Content = alternateAction;
                AlternateButton.Visibility = Visibility.Visible;
            }
        }

        internal static bool Confirm(DependencyObject owner, string title, string message, string action)
        {
            return Choose(owner, title, message, action, null) == ConfirmationChoice.Confirm;
        }

        internal static ConfirmationChoice Choose(DependencyObject owner, string title, string message, string action, string alternateAction)
        {
            var dialog = new ConfirmationWindow(title, message, action, alternateAction)
            {
                Owner = owner as Window ?? GetWindow(owner)
            };
            dialog.ShowDialog();
            return dialog._choice;
        }

        private void Accept(object sender, RoutedEventArgs args)
        {
            _choice = ConfirmationChoice.Confirm;
            DialogResult = true;
        }

        private void AcceptAlternate(object sender, RoutedEventArgs args)
        {
            _choice = ConfirmationChoice.Alternate;
            DialogResult = true;
        }
    }
}
