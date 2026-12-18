using System;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.StyleContext;

namespace LibraryComponentEditor
{
    public partial class MetadataView
    {
        private Func<StyleFeatures> _readObjectFeatures;
        private Action<RengaObjectType> _saveObjectType;
        private RengaObjectType _objectType;
        private bool _updatingObjectType;

        internal void LoadObjectContext(string script, Func<StyleFeatures> readFeatures, Action<RengaObjectType> saveType)
        {
            _readObjectFeatures = readFeatures;
            _saveObjectType = saveType;
            ObjectTypeInput.ItemsSource = RengaObjectType.All;
            RefreshObjectContext(script);
        }

        internal void RefreshObjectContext(string script)
        {
            if (_readObjectFeatures == null || script == null)
                return;
            RengaObjectType type;
            try
            {
                type = LuaObjectTypeHeader.Read(script);
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                SetObjectType(RengaObjectType.Default, "Не удалось прочитать контекст LCE. " + error.Message);
                return;
            }
            SetObjectType(type, GetCompatibilityWarning(type));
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

            try
            {
                // Saving Lua raises the same source notification as undo, redo and reload.
                _saveObjectType(next);
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                SetObjectType(_objectType ?? RengaObjectType.Default,
                    "Не удалось сохранить тип объекта. " + error.Message);
            }
        }

        private string GetCompatibilityWarning(RengaObjectType type)
        {
            try
            {
                var unsupported = _readObjectFeatures() & ~type.Features;
                return unsupported == StyleFeatures.None ? "" :
                    "Для выбранного типа не поддерживается: " +
                    string.Join(", ", RengaObjectType.Describe(unsupported)) + ".";
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                return "Не удалось проверить совместимость исходников. " + error.Message;
            }
        }
    }
}
