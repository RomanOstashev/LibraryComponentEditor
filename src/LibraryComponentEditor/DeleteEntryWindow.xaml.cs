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

        private void Confirm(object sender, RoutedEventArgs args)
        {
            DialogResult = true;
        }
    }
}
