using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class OpenStyleTemplateWindow : Window
    {
        internal StyleTemplate Template { get; private set; }

        internal OpenStyleTemplateWindow(string currentParametersPath)
        {
            InitializeComponent();
            if (currentParametersPath != null)
                FolderInput.Text = Path.GetDirectoryName(currentParametersPath);
        }

        private void FolderChanged(object sender, TextChangedEventArgs args)
        {
            ErrorText.Text = "";
            OpenButton.IsEnabled = !string.IsNullOrWhiteSpace(FolderInput.Text);
        }

        private void BrowseFolder(object sender, RoutedEventArgs args)
        {
            try
            {
                string folder = FolderPicker.Show(new WindowInteropHelper(this).Handle, FolderInput.Text.Trim());
                if (folder != null)
                    FolderInput.Text = folder;
            }
            catch (Exception error) when (error is COMException || FileErrors.IsExpected(error))
            {
                ErrorText.Text = "Не удалось выбрать папку. " + error.Message;
            }
        }

        private void OpenTemplate(object sender, RoutedEventArgs args)
        {
            try
            {
                Template = StyleTemplateFiles.Load(FolderInput.Text.Trim());
            }
            catch (Exception error) when (FileErrors.IsExpected(error) || error is ArgumentException || error is NotSupportedException)
            {
                ErrorText.Text = "Не удалось открыть шаблон. " + error.Message;
                return;
            }
            DialogResult = true;
        }
    }
}
