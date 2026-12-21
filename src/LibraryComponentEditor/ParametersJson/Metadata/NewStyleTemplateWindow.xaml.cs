using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.StyleContext;

namespace LibraryComponentEditor
{
    public partial class NewStyleTemplateWindow : Window
    {
        internal StyleTemplate Template { get; private set; }

        public NewStyleTemplateWindow()
        {
            InitializeComponent();
            ObjectTypeInput.ItemsSource = RengaObjectType.All;
            ObjectTypeInput.SelectedItem = RengaObjectType.Default;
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
                StyleTemplateFiles.Create(FolderInput.Text, metadata, (RengaObjectType)ObjectTypeInput.SelectedItem);
                Template = StyleTemplateFiles.Load(FolderInput.Text);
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
