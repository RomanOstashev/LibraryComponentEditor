using System.Windows;
using System.Windows.Input;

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
        private readonly bool _confirmOnEnter;

        private ConfirmationWindow(string title, string message, string action, string alternateAction, bool confirmOnEnter)
        {
            InitializeComponent();
            _confirmOnEnter = confirmOnEnter;
            if (confirmOnEnter)
            {
                CancelButton.IsDefault = false;
                ConfirmButton.IsDefault = true;
                FocusManager.SetFocusedElement(this, ConfirmButton);
            }
            Title = title;
            MessageText.Text = message;
            ConfirmButton.Content = action;
            if (alternateAction != null)
            {
                AlternateButton.Content = alternateAction;
                AlternateButton.Visibility = Visibility.Visible;
            }
        }

        internal static bool Confirm(DependencyObject owner, string title, string message, string action, bool confirmOnEnter = false)
        {
            return Choose(owner, title, message, action, null, confirmOnEnter) == ConfirmationChoice.Confirm;
        }

        internal static ConfirmationChoice Choose(DependencyObject owner, string title, string message, string action, string alternateAction, bool confirmOnEnter = false)
        {
            var dialog = new ConfirmationWindow(title, message, action, alternateAction, confirmOnEnter)
            {
                Owner = owner as Window ?? GetWindow(owner)
            };
            dialog.ShowDialog();
            return dialog._choice;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs args)
        {
            base.OnPreviewKeyDown(args);
            if (!_confirmOnEnter || args.Handled || args.KeyboardDevice.Modifiers != ModifierKeys.None)
                return;
            if (args.Key == Key.Enter)
            {
                args.Handled = true;
                // Enter confirms by default, but an explicitly focused Cancel button
                // must still cancel (including keyboard navigation to that button).
                if (CancelButton.IsKeyboardFocusWithin || ReferenceEquals(args.OriginalSource, CancelButton))
                    DialogResult = false;
                else
                    Accept(this, args);
            }
            else if (args.Key == Key.Escape)
            {
                args.Handled = true;
                DialogResult = false;
            }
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
