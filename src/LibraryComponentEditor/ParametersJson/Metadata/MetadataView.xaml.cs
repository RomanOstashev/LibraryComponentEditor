using System;
using System.Windows.Controls;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor
{
    public partial class MetadataView : UserControl
    {
        private string _parametersPath;
        private StyleMetadata _savedMetadata;
        internal event Action<string, string, TemplateSelection?, TemplateSelection?> ChangeSaved;

        public MetadataView()
        {
            InitializeComponent();
        }

        internal void SetTemplate(string path, StyleMetadata metadata)
        {
            _parametersPath = null;
            _savedMetadata = metadata;
            SetText(MetadataNameInput, metadata.DefaultName);
            SetText(MetadataDescriptionInput, metadata.Description);
            SetText(MetadataVersionInput, metadata.Version);
            SetText(MetadataAuthorInput, metadata.Author);
            _parametersPath = path;
            MetadataFields.IsEnabled = true;
            MetadataStatus.Text = "";
        }

        private static void SetText(TextBox input, string text)
        {
            // Do not reset the caret of a field whose text did not change.
            if (input.Text != text)
                input.Text = text;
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
                var merged = StyleTemplateFiles.UpdateMetadata(_parametersPath, _savedMetadata, metadata,
                    (before, after) => ChangeSaved?.Invoke(before, after, null, null));
                SetTemplate(_parametersPath, merged);
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                MetadataStatus.Text = "Не удалось сохранить метаданные. " + error.Message;
            }
        }
    }
}
