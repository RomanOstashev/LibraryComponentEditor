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
            string diagnostic = _luaDiagnostics.Check(before);
            if (diagnostic != null)
                throw new IOException("Сначала устраните ошибку Lua. " + diagnostic);
            string after = LuaObjectTypeHeader.Write(before, type);
            if (!TrySaveScriptChange(before, after, null, null, out string error))
                throw new IOException(error);
            ModelingAvailabilityChanged?.Invoke();
        }

        internal StyleFeatures ReadObjectFeatures()
        {
            var analysis = _luaDiagnostics.Analyze(LuaText);
            if (analysis.Diagnostic != null)
                throw new IOException(analysis.Diagnostic);
            return analysis.UsedStyleFeatures | ReadPortFeatures(ParametersSource.Text);
        }

        private static StyleFeatures ReadPortFeatures(string parameters)
        {
            var json = ParametersDocument.ReadSource(parameters);
            return json.Element("ports")?.Elements("item")
                .Any(port => (string)port.Element("portRole") == "TransitPort") == true
                ? StyleFeatures.TransitPort : StyleFeatures.None;
        }
    }
}
