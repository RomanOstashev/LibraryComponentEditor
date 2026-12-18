using System;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor
{
    public partial class MetadataView : UserControl
    {
        private string _parametersPath;
        private Func<StyleFeatures> _readObjectFeatures;
        private Action<RengaObjectType> _saveObjectType;
        private RengaObjectType _objectType;
        private bool _updatingObjectType;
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

        internal void LoadObjectContext(string script, Func<StyleFeatures> readFeatures, Action<RengaObjectType> saveType)
        {
            _readObjectFeatures = readFeatures;
            _saveObjectType = saveType;
            ObjectTypeInput.ItemsSource = RengaObjectType.All;
            RefreshObjectContext(script, reset: true);
        }

        internal void RefreshObjectContext(string script, bool reset = false)
        {
            try
            {
                var type = RengaObjectContext.Read(script);
                if (reset || type != _objectType)
                    SetObjectType(type, "");
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                SetObjectType(RengaObjectType.Default, "Не удалось прочитать контекст LCE. " + error.Message);
            }
        }

        private void SetObjectType(RengaObjectType type, string warning)
        {
            _objectType = type;
            _updatingObjectType = true;
            try { ObjectTypeInput.SelectedItem = type; }
            finally { _updatingObjectType = false; }
            ObjectTypeCapabilities.Text = "Доступно: " + string.Join(", ", RengaObjectType.Describe(type.Features)) + ".";
            ObjectTypeWarning.Text = warning;
        }

        private void ObjectTypeChanged(object sender, SelectionChangedEventArgs args)
        {
            if (_updatingObjectType || _parametersPath == null || _readObjectFeatures == null
                || !(ObjectTypeInput.SelectedItem is RengaObjectType next) || next == _objectType)
                return;

            string warning;
            try
            {
                var unsupported = _readObjectFeatures() & ~next.Features;
                warning = unsupported == StyleFeatures.None ? "" :
                    "Для выбранного типа не поддерживается: " +
                    string.Join(", ", RengaObjectType.Describe(unsupported)) + ". Команды Lua и параметры не изменены.";
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                warning = "Не удалось проверить совместимость исходников. " + error.Message;
            }

            try
            {
                _saveObjectType(next);
                SetObjectType(next, warning);
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                SetObjectType(_objectType ?? RengaObjectType.Default,
                    "Не удалось сохранить тип объекта. " + error.Message);
            }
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
