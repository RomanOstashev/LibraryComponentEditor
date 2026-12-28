using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        internal bool TryApplyConstructionEdit(ConstructionEditRequest request, out Guid? resultId, out string error)
        {
            resultId = null;
            error = "Построение недоступно для текущего состояния модели.";
            string source = LuaText;
            if (_luaDocument == null || !LuaSource.IsEditing || source != request.Source)
            {
                error = "Текст Lua изменился после открытия карточки. Черновик сохранён. Отмените построение и откройте карточку заново.";
                return false;
            }

            SynchronizeLuaIfChanged(source);
            bool boolean = LuaPrimitiveSignatures.IsBoolean(request.Operation);
            bool basisEdit = request.Operation == LuaPrimitiveSignatures.PlacementOperation ||
                _luaDocument.IsBasisAction(request.TargetId ?? request.InputId);
            bool scale = request.Operation == LuaPrimitiveSignatures.ScaleOperation;
            bool transform = request.Operation == LuaPrimitiveSignatures.TransformOperation;
            bool requiresParameterSnapshot = boolean || scale || transform || request.Operation == LuaPrimitiveSignatures.PrismOperation ||
                basisEdit || request.PlacementId.HasValue || request.ChangePlacementBinding;
            if (requiresParameterSnapshot)
            {
                if (!CheckSavedParametersSnapshot(request.ParameterSnapshot, out error))
                    return false;
                RefreshParameterValues();
            }
            if (boolean)
            {
                if (!CanBoolean(request.Operation, request.Operands, request.TargetId))
                    return false;
                // Recheck the preview on the same saved parameter values before publishing.
                var result = PreviewBoolean(request.Operation, request.Operands);
                if (result.Preview == null)
                {
                    error = result.Error;
                    return false;
                }
            }
            if (!CheckParameterBindings(request.Bindings, request.Values, out error))
                return false;
            var change = _luaDocument.PrepareEdit(request, out error);
            if (change == null || basisEdit && !PreservesPlacedMeshes(change, out error))
                return false;

            if ((scale || transform) && !PreservesActionMeshes(change, out error))
                return false;
            if (requiresParameterSnapshot && !CheckSavedParametersSnapshot(request.ParameterSnapshot, out error))
                return false;
            var selection = new TemplateSelection(TemplateSelectionKind.Construction, change.Name);
            TemplateSelection? previous = request.TargetId.HasValue ? selection : request.InputId.HasValue
                ? new TemplateSelection(TemplateSelectionKind.Construction, _luaDocument.Model.GetNode(request.InputId.Value).Name)
                : (TemplateSelection?)null;
            if (!TryCommitModelingChange(source, change, previous, selection, out error))
                return false;

            resultId = FindConstruction(change.Name);
            return true;
        }

        private bool PreservesActionMeshes(LuaConstructionDocument.Change change, out string error)
        {
            error = null;
            foreach (var node in change.Snapshot.Model.Nodes.Where(node => node.Output == ConstructionOutput.Solid))
            {
                var recipe = change.Snapshot.Values.GetSolid(change.Snapshot.IndexOf(node.Id));
                if (ModelingWorkspace.PrimitivePreview.FromRecipe(recipe) != null)
                    continue;
                var old = _luaDocument.Model.Nodes.FirstOrDefault(candidate => candidate.Id == node.Id);
                if (old != null && ModelingWorkspace.PrimitivePreview.FromRecipe(_luaDocument.GetWorkingBody(old.Id)) == null)
                    continue;
                error = $"Преобразование приводит к недопустимой геометрии тела «{node.Name}».";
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
                error = "Не удалось безопасно сохранить тела при изменении системы координат.";
                return false;
            }
            for (int i = 0; i < before.Length; i++)
            {
                var old = _luaDocument.GetWorkingBody(before[i].Id);
                var updated = change.Snapshot.Values.GetSolid(change.Snapshot.IndexOf(after[i].Id));
                if (SameRecipe(old, updated))
                    continue;
                if (ModelingWorkspace.PrimitivePreview.FromRecipe(updated) == null &&
                    ModelingWorkspace.PrimitivePreview.FromRecipe(old) != null)
                {
                    error = $"Изменение системы координат приводит к вырождению тела «{after[i].Name}».";
                    return false;
                }
            }
            return true;
        }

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

        private bool CheckSavedParametersSnapshot(string expected, out string error)
        {
            error = "Исходники изменились. Сохраните параметры и повторите операцию.";
            try
            {
                return _template != null && expected != null && !ParametersSource.HasChanges &&
                    ParametersSource.SavedText == expected && File.ReadAllText(_template.ParametersPath) == expected;
            }
            catch (Exception exception) when (FileErrors.IsExpected(exception))
            {
                error = "Не удалось проверить параметры стиля. " + exception.Message;
                return false;
            }
        }

        private bool CheckParameterBindings(StyleParameterOption[] bindings, double[] values, out string error)
        {
            error = null;
            if (!bindings.Any(binding => binding != null))
                return true;

            try
            {
                ParametersSource.Refresh();
                if (File.ReadAllText(_template.ParametersPath) != ParametersSource.SavedText)
                {
                    error = "parameters.json изменён на диске. Перечитайте файл и проверьте связи в черновике.";
                    return false;
                }
            }
            catch (Exception exception) when (FileErrors.IsExpected(exception))
            {
                error = "Не удалось проверить параметры стиля. " + exception.Message;
                return false;
            }

            RefreshParameterValues();
            for (int i = 0; i < bindings.Length; i++)
            {
                var binding = bindings[i];
                if (binding != null && (ParameterValues?.TryGetBinding(binding, out double current) != true
                    || current != values[i]))
                {
                    error = "Параметры стиля изменились. Проверьте значения в черновике.";
                    return false;
                }
            }
            return true;
        }

        internal bool TryChangeCylinderBase(string expected, Guid id, string operation, out Guid? resultId, out string error, string expectedParameterSnapshot = null)
        {
            resultId = null;
            error = "Сохраните Lua и откройте актуальную карточку цилиндра.";
            if (_luaDocument == null || !LuaSource.IsEditing || HasUnsavedLua || expected != LuaText)
                return false;
            SynchronizeLuaIfChanged(expected);
            string parameterSnapshot = expectedParameterSnapshot ?? SavedParameterSnapshot;
            if (!CheckSavedParametersSnapshot(parameterSnapshot, out error))
                return false;
            RefreshParameterValues();
            var change = _luaDocument.PrepareCylinderBaseChange(expected, id, operation, out error);
            if (change == null)
                return false;
            var changedId = change.Snapshot.FindConstruction(change.Name);
            if (!changedId.HasValue || ModelingWorkspace.PrimitivePreview.FromRecipe(
                change.Snapshot.Values.GetSolid(change.Snapshot.IndexOf(changedId.Value))) == null)
            {
                error = "Габариты выходят за допустимый диапазон.";
                return false;
            }
            var selection = new TemplateSelection(TemplateSelectionKind.Construction, change.Name);
            if (!CheckSavedParametersSnapshot(parameterSnapshot, out error) ||
                !TryCommitModelingChange(expected, change, selection, selection, out error))
                return false;
            resultId = FindConstruction(change.Name);
            return resultId.HasValue;
        }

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
            return ids.SelectMany(id => _luaDocument.Model.GetRemovalOrder(id))
                .Where(node => !selected.Contains(node.Id)).Distinct().Select(node => node.Name).ToArray();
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

        private bool TryCommitModelingChange(string source, LuaConstructionDocument.Change change,
            TemplateSelection? undoSelection, TemplateSelection? redoSelection, out string error)
        {
            if (!TrySaveScriptChange(source, change.Text, undoSelection, redoSelection, out error))
                return false;
            _luaDocument.Accept(change);
            PublishLuaModel();
            return true;
        }

        internal bool TryEditLuaNumber(string expectedText, Guid nodeId, int argumentIndex, double value)
        {
            string source = LuaSource.Text;
            if (_luaDocument == null || !LuaSource.IsEditing || source != expectedText ||
                !_luaDocument.TryGetNumberEdit(source, nodeId, argumentIndex, value, out var range, out var replacement))
                return false;

            LuaSource.ReplaceText(range.Start, range.Length, replacement);
            SynchronizeLua();
            return true;
        }

        internal double[] PreviewConstructionEdit(ConstructionEditRequest request, out string error)
        {
            error = "Текст Lua изменился. Откройте карточку построения заново.";
            if (_luaDocument == null || LuaText != request.Source)
                return null;
            return _luaDocument.PrepareEdit(request, out error)?.PrimitiveValues;
        }

        internal bool TrySetArgumentLiteral(string source, Guid id, int field, double value, out string error, string expectedParameterSnapshot = null)
        {
            error = "Перед заменой связи числом сохраните правки Lua.";
            if (_luaDocument == null || source != LuaText || HasUnsavedLua)
                return false;
            if (expectedParameterSnapshot != null && !CheckSavedParametersSnapshot(expectedParameterSnapshot, out error))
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
            if (expectedParameterSnapshot != null && !CheckSavedParametersSnapshot(expectedParameterSnapshot, out error))
                return false;
            var selection = new TemplateSelection(TemplateSelectionKind.Construction, change.Name);
            return TryCommitModelingChange(source, change, selection, selection, out error);
        }
    }
}
