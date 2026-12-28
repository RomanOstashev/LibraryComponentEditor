using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        internal double[] GetBasis(Guid id) => IsBasisAction(id) ? _snapshot.Values.GetPlacement(_snapshot.IndexOf(id)) : null;

        internal double[] GetBasisPreview(Guid id) => _snapshot.TryGetIndex(id, out int index) &&
            _snapshot.Analysis.Constructions[index].Output == ConstructionOutput.Auxiliary
            ? (_trialValues ?? _snapshot.Values).GetPlacement(index) : null;

        internal bool IsBasisAction(Guid? id) => id.HasValue &&
            _snapshot.EditableEntryFor(id.Value)?.Output == ConstructionOutput.Auxiliary &&
            _snapshot.Values.GetPlacement(_snapshot.IndexOf(id.Value)) != null;

        internal double[] GetBasisActionPreview(ConstructionEditRequest request, out double[] arguments, out string error)
        {
            arguments = null;
            var change = PrepareEdit(request, out error);
            var snapshot = change?.Snapshot;
            var id = snapshot?.FindConstruction(change.Name);
            if (!id.HasValue)
                return null;
            var model = snapshot.Model;
            Guid root = model.GetSceneSelectionRoot(model.GetNode(id.Value)).Id;
            // Editing a constructor or an earlier transform must preview the
            // terminal frame that its consumers will receive after the edit.
            var terminal = model.Nodes.Last(node => node.Output == ConstructionOutput.Auxiliary &&
                LuaPrimitiveSignatures.IsBasisOperation(node.Operation) && model.GetSceneSelectionRoot(node).Id == root);
            var result = snapshot.Values.GetPlacement(snapshot.IndexOf(terminal.Id));
            if (result != null)
            {
                arguments = change.PrimitiveValues;
                error = null;
            }
            else
                error = "Не удалось вычислить итоговое положение системы координат.";
            return result;
        }

        private bool CanDeriveBasis(Guid id, string operation)
        {
            int index = _snapshot.IndexOf(id);
            if (!LuaPrimitiveSignatures.IsTransform(operation) && operation != LuaPrimitiveSignatures.CloneOperation ||
                _snapshot.Values.GetPlacement(index) == null)
                return false;
            // A transform must modify the final declaration of the mutable basis,
            // not append to an intermediate version or to opaque Lua aliases.
            return !_snapshot.Analysis.Constructions.Any(other => other.Output == ConstructionOutput.Auxiliary &&
                LuaPrimitiveSignatures.IsTransform(other.Operation) && other.Inputs[0] == index)
                && _snapshot.Analysis.Publication != null;
        }

        private Change PrepareBasisAction(ConstructionEditRequest request, out string error)
        {
            error = "Не удалось безопасно выполнить действие с системой координат.";
            string operation = request.Operation;
            if (!HasValidEditArguments(request.Values, request.Bindings, LuaPrimitiveSignatures.TransformCount(operation)) ||
                request.LiteralOverrides != null && request.LiteralOverrides.Length != request.Values.Length)
                return null;
            var id = (request.TargetId ?? request.InputId).Value;
            var entry = _snapshot.EditableEntryFor(id);
            if (entry == null)
                return null;
            int inputIndex = _snapshot.IndexOf(id);
            string text, name;
            int offset = entry.DeclarationStart;
            if (request.TargetId.HasValue)
            {
                if (entry.Operation != operation || !LuaPrimitiveSignatures.IsTransform(operation))
                    return null;
                var previous = _snapshot.Values.GetTransform(inputIndex);
                if (previous == null)
                    return null;
                name = entry.Name;
                var locals = new LuaParameterLocals(_snapshot.Analysis, offset, entry.ParameterScopeOffset);
                var references = ResolvePrimitiveExpressions(request.Bindings, request.Formulas, locals, offset, ref error, operation);
                if (references == null)
                    return null;
                text = locals.InsertDeclarations(PrimitiveLuaEdit.Edit(request.Source, entry, request.Values.Length, previous, request.Values, references,
                    literalOverrides: request.LiteralOverrides));
            }
            else
            {
                if (!CanDeriveBasis(id, operation))
                    return null;
                int end = entry.Start + entry.Length;
                if (operation == LuaPrimitiveSignatures.CloneOperation)
                {
                    name = LuaTextEdits.GetIndexedName(new HashSet<string>(_snapshot.Analysis.Identifiers, StringComparer.Ordinal), "placement_", 1);
                    text = LuaTextEdits.InsertLines(request.Source, end, new[] { $"local {name} = {entry.SolidName}:Clone()" });
                }
                else
                {
                    var locals = new LuaParameterLocals(_snapshot.Analysis, offset, entry.ParameterScopeOffset);
                    var references = ResolvePrimitiveExpressions(request.Bindings, request.Formulas, locals, offset, ref error, operation);
                    if (references == null)
                        return null;
                    string method = PrimitiveLuaEdit.ActionMethod(operation, request.Values, references);
                    name = LuaPrimitiveSignatures.InlineActionName(entry.SolidName, operation, entry.InlineOrdinal + 1);
                    text = locals.InsertDeclarations(request.Source.Insert(end, method));
                }
            }

            var snapshot = AnalyzeEditedConstruction(text, name, operation, out int index, ref error);
            if (snapshot == null || snapshot.Analysis.Constructions[index].Output != ConstructionOutput.Auxiliary ||
                snapshot.Values.GetPlacement(index) == null ||
                !MatchesPublishedResults(snapshot, Model.ResultSolids.Select(node => node.Name)))
                return null;
            var values = operation == LuaPrimitiveSignatures.CloneOperation ? Array.Empty<double>() : snapshot.Values.GetTransform(index);
            if (!MatchesEditedArguments(snapshot.Analysis, index, request.Values, values, request.Bindings, request.Formulas))
                return null;
            return new Change(text, snapshot, name, values);
        }
    }
}
