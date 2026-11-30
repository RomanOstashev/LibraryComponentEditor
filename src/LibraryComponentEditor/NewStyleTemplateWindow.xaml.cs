using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace LibraryComponentEditor
{
    public partial class NewStyleTemplateWindow : Window, Forms.IWin32Window
    {
        public NewStyleTemplateWindow()
        {
            InitializeComponent();
            StyleNameInput.TextChanged += InputsChanged;
            FolderInput.TextChanged += InputsChanged;
        }

        IntPtr Forms.IWin32Window.Handle => new WindowInteropHelper(this).Handle;

        private void InputsChanged(object sender, TextChangedEventArgs args)
        {
            ErrorText.Text = string.Empty;
            CreateButton.IsEnabled = !string.IsNullOrWhiteSpace(StyleNameInput.Text)
                && Directory.Exists(FolderInput.Text);
        }

        private void BrowseFolder(object sender, RoutedEventArgs args)
        {
            using (var picker = new Forms.FolderBrowserDialog())
            {
                picker.Description = "Выберите папку для файлов шаблона стиля";
                picker.SelectedPath = FolderInput.Text;
                if (picker.ShowDialog(this) == Forms.DialogResult.OK)
                    FolderInput.Text = picker.SelectedPath;
            }
        }

        private void CreateTemplate(object sender, RoutedEventArgs args)
        {
            try
            {
                StyleTemplateFiles.Create(FolderInput.Text, StyleNameInput.Text.Trim());
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                ErrorText.Text = "Не удалось создать шаблон. " + error.Message;
                return;
            }
            DialogResult = true;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs args)
        {
            base.OnPreviewKeyDown(args);
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                DialogResult = false;
            }
        }
    }
}
