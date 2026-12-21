using System;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        internal string SavePortFace(string name, string expectedScript, Guid body, int face)
        {
            if (!TryReadPortSources(name, out string error))
                return error;
            if (LuaText != expectedScript)
                return "Исходник Lua изменился. Откройте размещение порта заново.";
            var change = _luaDocument.PreparePortFace(LuaText, name, body, face, out error);
            if (change == null)
                return error ?? "Построение нельзя безопасно связать с портом.";
            var selection = new TemplateSelection(TemplateSelectionKind.Port, name);
            return TryCommitModelingChange(LuaText, change, selection, selection, out error) ? null : error;
        }
    }
}
