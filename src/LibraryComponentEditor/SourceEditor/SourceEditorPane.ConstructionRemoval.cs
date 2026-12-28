using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        internal bool CanRemoveConstruction(Guid id) =>
            LuaSource.IsEditing && _luaDocument?.CanRemove(LuaText, id) == true;

        internal string[] GetRemovalDependents(Guid id) =>
            CanRemoveConstruction(id) ? _luaDocument.Model.GetRemovalOrder(id)
                .Where(node => node.Id != id).Select(node => node.Name).ToArray() : Array.Empty<string>();

        internal bool TryRemoveConstruction(Guid id, out string error, bool cascade = false)
        {
            error = "Выберите распознанное построение в актуальном дереве.";
            if (!LuaSource.IsEditing || _luaDocument == null)
                return false;

            string source = LuaText;
            var change = cascade ? _luaDocument.PrepareCascadeRemoval(source, id, out error)
                : _luaDocument.PrepareRemoval(source, id, out error);
            if (change == null)
                return false;

            var selection = new TemplateSelection(TemplateSelectionKind.Construction, change.Name);
            return TryCommitModelingChange(source, change, selection, null, out error);
        }

        internal bool CanRemoveConstructions(Guid[] ids, string[] ports) =>
            !HasUnsavedLua && ids.Length + ports.Length > 0 &&
            ids.All(CanRemoveConstruction) && ports.All(CanRemovePortPlacement);

        internal string[] GetBatchRemovalDependents(Guid[] ids)
        {
            var selected = new HashSet<Guid>(ids);
            return _luaDocument.Model.GetRemovalOrder(ids)
                .Where(node => !selected.Contains(node.Id)).Select(node => node.Name).ToArray();
        }

        internal bool TryRemoveConstructions(Guid[] ids, string[] ports, out string error)
        {
            error = "Выберите распознанные построения в актуальном дереве.";
            if (!CanRemoveConstructions(ids, ports))
                return false;

            string source = LuaText;
            string parameters = SavedParameterSnapshot;
            if (ports.Length != 0)
            {
                if (!CheckSavedParametersSnapshot(parameters, out error))
                    return false;
                if (ports.Any(port => !HasUniquePortDefinition(port)))
                {
                    error = MissingPortDefinition;
                    return false;
                }
            }

            var change = _luaDocument.PrepareBatchRemoval(source, ids, ports, out error);
            if (change == null || ports.Length != 0 && !CheckSavedParametersSnapshot(parameters, out error))
                return false;
            var selection = new TemplateSelection(ids.Length != 0 ? TemplateSelectionKind.Construction :
                TemplateSelectionKind.Port, change.Name);
            return TryCommitModelingChange(source, change, selection, null, out error);
        }

    }
}
