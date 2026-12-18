using System;
using System.Windows.Controls;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor
{
    public partial class MetadataView : UserControl
    {
        private string _parametersPath;
        internal event Action<string, string, TemplateSelection?, TemplateSelection?> ChangeSaved;

        public MetadataView()
        {
            InitializeComponent();
        }

        internal void SetTemplate(string path, StyleMetadata metadata)
        {
            _parametersPath = null;
            MetadataNameInput.Text = metadata.DefaultName;
            MetadataDescriptionInput.Text = metadata.Description;
            MetadataVersionInput.Text = metadata.Version;
            MetadataAuthorInput.Text = metadata.Author;
            _parametersPath = path;
            MetadataFields.IsEnabled = true;
            MetadataStatus.Text = "";
        }

        private void MetadataChanged(object sender, TextChangedEventArgs args)
        {
            if (_parametersPath == null)
                return;

            var metadata = new StyleMetadata
            {
                DefaultName = MetadataNameInput.Text,
                Description = MetadataDescriptionInput.Text,
                Version = MetadataVersionInput.Text,
                Author = MetadataAuthorInput.Text
            };
            try
            {
                StyleTemplateFiles.UpdateMetadata(_parametersPath, metadata,
                    (before, after) => ChangeSaved?.Invoke(before, after, null, null));
                MetadataStatus.Text = "";
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                MetadataStatus.Text = "Не удалось сохранить метаданные. " + error.Message;
            }
        }
    }
}
