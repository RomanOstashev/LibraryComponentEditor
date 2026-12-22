using System;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.Stdl
{
    public partial class RstBuilderSettingsWindow : Window
    {
        private readonly RstBuilderSettings _settings;
        internal string BuilderPath { get; private set; }

        internal RstBuilderSettingsWindow(RstBuilderSettings settings, string storedPath, string error)
        {
            _settings = settings;
            InitializeComponent();
            PathInput.Text = storedPath;
            if (!string.IsNullOrEmpty(error))
                ErrorText.Text = error;
        }

        private void Browse(object sender, RoutedEventArgs args)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Выбрать RstBuilder.exe",
                Filter = "RstBuilder.exe|RstBuilder.exe",
                CheckFileExists = true,
                Multiselect = false
            };
            if (RstBuilderSettings.IsAvailable(PathInput.Text))
                dialog.InitialDirectory = Path.GetDirectoryName(PathInput.Text);
            if (dialog.ShowDialog(this) == true)
                PathInput.Text = dialog.FileName;
        }

        private void Save(object sender, RoutedEventArgs args)
        {
            try
            {
                BuilderPath = _settings.SavePath(PathInput.Text);
                DialogResult = true;
            }
            catch (Exception error) when (FileErrors.IsExpected(error) || error is ArgumentException || error is NotSupportedException)
            {
                ErrorText.Text = "Не удалось сохранить путь. " + error.Message;
            }
        }
    }
}
