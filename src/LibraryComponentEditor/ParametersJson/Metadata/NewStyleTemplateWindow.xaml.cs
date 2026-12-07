using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class NewStyleTemplateWindow : Window
    {
        internal string CreatedParametersPath { get; private set; }
        internal StyleMetadata CreatedMetadata { get; private set; }

        public NewStyleTemplateWindow()
        {
            InitializeComponent();
            StyleNameInput.TextChanged += InputsChanged;
            FolderInput.TextChanged += InputsChanged;
        }

        private void InputsChanged(object sender, TextChangedEventArgs args)
        {
            ErrorText.Text = string.Empty;
            CreateButton.IsEnabled = !string.IsNullOrWhiteSpace(StyleNameInput.Text)
                && Directory.Exists(FolderInput.Text);
        }

        private void BrowseFolder(object sender, RoutedEventArgs args)
        {
            try
            {
                string selectedFolder = FolderPicker.Show(new WindowInteropHelper(this).Handle, FolderInput.Text);
                if (selectedFolder != null)
                    FolderInput.Text = selectedFolder;
            }
            catch (Exception error) when (error is COMException || error is IOException || error is UnauthorizedAccessException)
            {
                ErrorText.Text = "Не удалось открыть диалог выбора папки. " + error.Message;
            }
        }

        private void CreateTemplate(object sender, RoutedEventArgs args)
        {
            var metadata = new StyleMetadata { DefaultName = StyleNameInput.Text.Trim() };
            try
            {
                CreatedParametersPath = StyleTemplateFiles.Create(FolderInput.Text, metadata);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                ErrorText.Text = "Не удалось создать шаблон. " + error.Message;
                return;
            }
            CreatedMetadata = metadata;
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
