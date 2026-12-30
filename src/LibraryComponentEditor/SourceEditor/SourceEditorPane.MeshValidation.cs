using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        private static bool HasValidEditedMesh(LuaConstructionDocument.Change change, out string error)
        {
            error = null;
            var id = change.Snapshot.FindConstruction(change.Name);
            if (id.HasValue && ModelingWorkspace.PrimitivePreview.FromRecipe(
                change.Snapshot.Values.GetSolid(change.Snapshot.IndexOf(id.Value))) != null)
                return true;
            error = "Не удалось построить сетку тела. Проверьте параметры и размещение.";
            return false;
        }

        private bool PreservesActionMeshes(LuaConstructionDocument.Change change, out string error)
        {
            error = null;
            var oldNodes = _luaDocument.Model.Nodes.ToDictionary(node => node.Id);
            foreach (var node in change.Snapshot.Model.Nodes.Where(node => node.Output == ConstructionOutput.Solid))
            {
                var recipe = change.Snapshot.Values.GetSolid(change.Snapshot.IndexOf(node.Id));
                bool existed = oldNodes.ContainsKey(node.Id);
                var previous = existed ? _luaDocument.GetWorkingBody(node.Id) : null;
                if (existed ? PreservesValidMesh(previous, recipe) : ModelingWorkspace.PrimitivePreview.FromRecipe(recipe) != null)
                    continue;
                error = $"Преобразование не применено: геометрия тела «{node.Name}» станет недопустимой. Проверьте параметры преобразования.";
                return false;
            }
            return true;
        }

        private bool PreservesPlacedMeshes(LuaConstructionDocument.Change change, out string error)
        {
            error = null;
            // A basis edit preserves solid declaration order, including
            // unpublished operands and inline transforms. Validate the actual
            // placed mesh, not merely the auxiliary frame or its source spans.
            var before = _luaDocument.Model.Nodes.Where(node => node.Output == ConstructionOutput.Solid).ToArray();
            var after = change.Snapshot.Model.Nodes.Where(node => node.Output == ConstructionOutput.Solid).ToArray();
            if (before.Length != after.Length)
            {
                error = "Система координат не изменена: изменилось число распознанных тел. Проверьте исходники Lua.";
                return false;
            }
            for (int i = 0; i < before.Length; i++)
            {
                var old = _luaDocument.GetWorkingBody(before[i].Id);
                var updated = change.Snapshot.Values.GetSolid(change.Snapshot.IndexOf(after[i].Id));
                if (!PreservesValidMesh(old, updated))
                {
                    error = $"Система координат не изменена: геометрия тела «{after[i].Name}» станет недопустимой. Проверьте начало и направления осей.";
                    return false;
                }
            }
            return true;
        }

        // A modeling operation must not invalidate previously valid geometry.
        // Unchanged recipes need no remeshing, and unrelated invalid bodies
        // should not prevent editing a valid construction.
        private static bool PreservesValidMesh(SolidRecipe before, SolidRecipe after) =>
            SameRecipe(before, after) || ModelingWorkspace.PrimitivePreview.FromRecipe(after) != null
                || ModelingWorkspace.PrimitivePreview.FromRecipe(before) == null;

        private static bool SameRecipe(SolidRecipe before, SolidRecipe after)
        {
            if (before == null || after == null)
                return before == after;
            return before.Operation == after.Operation && before.Values.SequenceEqual(after.Values)
                && (before.Placement ?? Array.Empty<double>()).SequenceEqual(after.Placement ?? Array.Empty<double>())
                && before.Steps.Count == after.Steps.Count && before.Steps.Zip(after.Steps,
                    (x, y) => x.Operation == y.Operation && x.Values.SequenceEqual(y.Values)).All(equal => equal)
                && before.Operands.Count == after.Operands.Count &&
                    before.Operands.Zip(after.Operands, SameRecipe).All(equal => equal);
        }

    }
}
