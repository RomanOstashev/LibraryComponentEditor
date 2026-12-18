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
        private string _compatibilityWarning = "";
        private string _draftWarning = "";
        private string _saveError = "";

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
            RestoreObjectTypeSelection();
            ObjectTypeCapabilities.Text = type == null ? "" :
                "Доступно: " + string.Join(", ", RengaObjectType.Describe(type.Features)) + ".";
            _compatibilityWarning = warning;
            _saveError = "";
            ClearDraftCompatibilityWarning();
        }

        private void RestoreObjectTypeSelection()
        {
            _updatingObjectType = true;
            try { ObjectTypeInput.SelectedItem = _objectType; }
            finally { _updatingObjectType = false; }
        }

        internal void ClearDraftCompatibilityWarning()
        {
            _draftWarning = "";
            RenderObjectTypeWarnings();
        }

        private void RenderObjectTypeWarnings()
        {
            string message = _compatibilityWarning;
            foreach (string extra in new[] { _draftWarning, _saveError })
                if (extra.Length != 0)
                    message = message.Length == 0 ? extra : message + Environment.NewLine + extra;
            ObjectTypeWarning.Text = message;
        }

        private void ShowDraftCompatibilityWarning(RengaObjectType type)
        {
            string draftWarning = GetCompatibilityWarning(type, _readDraftPortFeatures);
            if (draftWarning.Length == 0)
                return;
            _draftWarning = "Черновик parameters.json: " + draftWarning;
            RenderObjectTypeWarnings();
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
                RestoreObjectTypeSelection();
                _saveError = "Не удалось сохранить тип объекта. " + error.Message;
                RenderObjectTypeWarnings();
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
