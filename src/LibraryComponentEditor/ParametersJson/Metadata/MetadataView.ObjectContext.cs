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
        private Func<StyleFeatures> _readDraftPortFeatures;
        private Action<RengaObjectType> _saveObjectType;
        private RengaObjectType _objectType;
        private bool _updatingObjectType;
        private string _objectTypeWarning;

        internal void LoadObjectContext(string script, Func<StyleFeatures> readFeatures,
            Func<StyleFeatures> readDraftPortFeatures, Action<RengaObjectType> saveType)
        {
            _readObjectFeatures = readFeatures;
            _readDraftPortFeatures = readDraftPortFeatures;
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
                SetObjectType(null, "Не удалось прочитать контекст LCE. " + error.Message);
                return;
            }
            SetObjectType(type, GetCompatibilityWarning(type, _readObjectFeatures));
        }

        private void SetObjectType(RengaObjectType type, string warning)
        {
            _objectType = type;
            _updatingObjectType = true;
            try { ObjectTypeInput.SelectedItem = type; }
            finally { _updatingObjectType = false; }
            ObjectTypeCapabilities.Text = type == null ? "" :
                "Доступно: " + string.Join(", ", RengaObjectType.Describe(type.Features)) + ".";
            _objectTypeWarning = warning;
            ClearDraftCompatibilityWarning();
        }

        internal void ClearDraftCompatibilityWarning() => ObjectTypeWarning.Text = _objectTypeWarning ?? "";

        private void ShowDraftCompatibilityWarning(RengaObjectType type)
        {
            string draftWarning = GetCompatibilityWarning(type, _readDraftPortFeatures);
            if (draftWarning.Length == 0)
                return;
            string message = "Черновик parameters.json: " + draftWarning;
            ObjectTypeWarning.Text = string.IsNullOrEmpty(_objectTypeWarning) ? message
                : _objectTypeWarning + Environment.NewLine + message;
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
                ShowDraftCompatibilityWarning(next);
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                SetObjectType(_objectType,
                    "Не удалось сохранить тип объекта. " + error.Message);
            }
        }

        private static string GetCompatibilityWarning(RengaObjectType type, Func<StyleFeatures> readFeatures)
        {
            try
            {
                var unsupported = readFeatures() & ~type.Features;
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
