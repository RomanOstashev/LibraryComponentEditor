using System;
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
