using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        internal bool TrialActive => _luaDocument?.TrialActive == true;
        internal IEnumerable<StyleParameterOption> TrialOptions =>
            _luaDocument?.TrialOptions ?? Enumerable.Empty<StyleParameterOption>();

        internal bool TrySetTrials(IReadOnlyDictionary<(string Group, string Name), double> values, out string error)
        {
            error = null;
            return _luaDocument != null && _luaDocument.TrySetTrials(values, out error);
        }

        internal double[] PreviewFormulas(string source, string operation, Guid? id, double[] values, StyleParameterOption[] bindings,
            string[] formulas, out string error, Guid? inputId = null)
        {
            error = "Текст Lua изменился. Откройте карточку построения заново.";
            if (_luaDocument == null || LuaText != source)
                return null;
            return _luaDocument.PreparePrimitive(source, operation, id, values, bindings, out error, formulas, inputId)?.PrimitiveValues;
        }

        internal bool TrySetArgumentLiteral(string source, string operation, Guid id, int field, double value, out string error)
        {
            error = "Перед заменой связи числом сохраните правки Lua.";
            if (_luaDocument == null || source != LuaText || HasUnsavedLua)
                return false;
            var change = _luaDocument.PrepareArgumentLiteral(source, id, field, value, out error);
            if (change == null)
                return false;
            var updated = change.Snapshot.FindConstruction(change.Name);
            if (!updated.HasValue || ModelingWorkspace.PrimitivePreview.FromRecipe(
                change.Snapshot.Values.GetSolid(change.Snapshot.IndexOf(updated.Value))) == null)
            {
                error = "Габариты выходят за допустимый диапазон.";
                return false;
            }
            var selection = new TemplateSelection(TemplateSelectionKind.Construction, change.Name);
            return TryCommitModelingChange(source, change, selection, selection, out error);
        }
    }
}
