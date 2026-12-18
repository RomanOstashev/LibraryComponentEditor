using System.IO;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.StyleContext;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        internal void SaveObjectType(RengaObjectType type)
        {
            if (!LuaSource.IsEditing || HasUnsavedLua)
                throw new IOException("Сохраните или отмените правки Lua перед сменой типа.");
            string before = LuaText;
            RequireValidObjectScript(before, "Сначала устраните ошибку Lua.");
            if (!ParametersSource.Refresh())
                throw new IOException("Сначала перечитайте parameters.json и разрешите конфликт исходников.");
            string after = LuaObjectTypeHeader.Write(before, type);
            RequireValidObjectScript(after, "Запись заголовка нарушит синтаксис Lua.");
            if (!TrySaveScriptChange(before, after, null, null, out string error))
                throw new IOException(error);
            ModelingAvailabilityChanged?.Invoke();
        }

        private void RequireValidObjectScript(string script, string message)
        {
            string diagnostic = _luaDiagnostics.Check(script);
            if (diagnostic != null)
                throw new IOException(message + " " + diagnostic);
        }

        internal StyleFeatures ReadObjectFeatures()
        {
            var analysis = _luaDiagnostics.Analyze(LuaSource.SavedText);
            if (analysis.Diagnostic != null)
                throw new IOException(analysis.Diagnostic);
            return analysis.UsedStyleFeatures | ReadPortFeatures(ParametersSource.SavedText);
        }

        internal StyleFeatures ReadDraftPortFeatures()
        {
            if (!ParametersSource.HasChanges)
                return StyleFeatures.None;
            var draft = ReadPortFeatures(ParametersSource.Text);
            // Do not display the same problem twice if it is already in the saved file.
            return draft & ~ReadPortFeatures(ParametersSource.SavedText);
        }

        private static StyleFeatures ReadPortFeatures(string parameters)
        {
            var json = ParametersDocument.ReadSource(parameters);
            return json.Element("ports")?.Elements("item")
                .Any(port => port.Element("portRole") != null) == true
                ? StyleFeatures.ExplicitPortRole : StyleFeatures.None;
        }
    }
}
