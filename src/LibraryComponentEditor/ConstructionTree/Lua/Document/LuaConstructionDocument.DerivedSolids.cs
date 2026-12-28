using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        internal bool CanDerive(string source, Guid id, string operation)
        {
            var entry = IsCurrent(source) ? _snapshot.EditableEntryFor(id) : null;
            var publication = _snapshot.Analysis.Publication;
            if (entry?.Output == ConstructionOutput.Auxiliary)
                return CanDeriveBasis(id, operation);
            if (entry?.Output != ConstructionOutput.Solid || publication == null
                || !publication.AvailableSolids.Contains(entry.SolidName))
                return false;

            bool clone = operation == LuaPrimitiveSignatures.CloneOperation;
            bool transform = LuaPrimitiveSignatures.IsTransform(operation);
            if (operation == LuaPrimitiveSignatures.TransformOperation && !TransformPlacementChoices(source, null, id).Any())
                return false;
            var role = Model.GetRole(id);
            if (role == ConstructionRole.Result)
                return clone || transform && _snapshot.Values.GetSolid(_snapshot.IndexOf(id)) != null;

            // A consumed body can be copied without modifying it. Moving it
            // must instead extend its declaration before every Boolean consumer,
            // not append a newly published version after the operation.
            return role == ConstructionRole.Operand && IsBooleanOperand(id)
                && HasAvailableBooleanBinding(id)
                && (clone || transform && CanTransformOperandInline(id, entry));
        }

        private bool IsBooleanOperand(Guid id) => Model.GetDependents(id).Any(node =>
            LuaPrimitiveSignatures.IsBoolean(node.Operation) &&
            node.Inputs.Any(input => input.ConsumesSolid && input.NodeId == id));

        private static bool SupportsInlineTransform(LuaConstruction entry) =>
            entry.InlineOrdinal > 0 || entry.Operation == LuaPrimitiveSignatures.CloneOperation
                || LuaPrimitiveSignatures.HasEditablePlacement(entry.Operation);

        private bool CanTransformOperandInline(Guid id, LuaConstruction entry) =>
            SupportsInlineTransform(entry) &&
            !_snapshot.Analysis.Additions.Any(add => add.Body == _snapshot.IndexOf(id));

        private Change PrepareDerived(ConstructionEditRequest request, out string error)
        {
            var basisId = request.TargetId ?? request.InputId;
            if (basisId.HasValue && IsCurrent(request.Source) &&
                _snapshot.EditableEntryFor(basisId.Value)?.Output == ConstructionOutput.Auxiliary)
                return PrepareBasisAction(request, out error);
            string source = request.Source;
            string operation = request.Operation;
            var id = request.TargetId;
            var inputId = request.InputId;
            var values = request.Values;
            var bindings = request.Bindings;
            var formulas = request.Formulas;
            error = "Для этого построения не удалось безопасно записать операцию в Lua.";
            if (!IsCurrent(source) || !HasValidEditArguments(values, bindings, LuaPrimitiveSignatures.TransformCount(operation))
                || request.LiteralOverrides != null && request.LiteralOverrides.Length != values.Length)
                return null;

            string text;
            string name;
            string input;
            if (id.HasValue)
            {
                var entry = _snapshot.EditableEntryFor(id.Value);
                if (entry?.Operation != operation || !LuaPrimitiveSignatures.IsTransform(operation))
                    return null;
                var previous = _snapshot.Values.GetTransform(_snapshot.IndexOf(id.Value));
                if (previous == null)
                    return null;
                name = entry.Name;
                input = _snapshot.Analysis.Constructions[entry.Inputs[0]].Name;
                if (operation == LuaPrimitiveSignatures.TransformOperation)
                {
                    if (!TryTransformPlacement(request, out var placement) || entry.PlacementArgumentLength <= 0)
                        return null;
                    text = source.Remove(entry.PlacementArgumentOffset, entry.PlacementArgumentLength)
                        .Insert(entry.PlacementArgumentOffset, placement.SolidName);
                }
                else
                {
                    var locals = new LuaParameterLocals(_snapshot.Analysis, entry.DeclarationStart, entry.ParameterScopeOffset);
                    var references = ResolvePrimitiveExpressions(bindings, formulas, locals, entry.DeclarationStart, ref error, operation);
                    if (references == null)
                        return null;
                    text = locals.InsertDeclarations(PrimitiveLuaEdit.Edit(source, entry, values.Length, previous, values, references, literalOverrides: request.LiteralOverrides));
                }
            }
            else
            {
                if (!inputId.HasValue || !CanDerive(source, inputId.Value, operation))
                    return null;
                input = Model.GetNode(inputId.Value).Name;
                string placementName = null;
                if (operation == LuaPrimitiveSignatures.TransformOperation)
                {
                    if (!TryTransformPlacement(request, out var placement))
                        return null;
                    placementName = placement.SolidName;
                }
                text = CreateDerived(source, operation, inputId.Value, values, bindings, formulas, out name, ref error, placementName);
            }
            var snapshot = AnalyzeEditedConstruction(text, name, operation, out int index, ref error);
            if (snapshot == null)
                return null;

            var analysis = snapshot.Analysis;
            var result = operation == LuaPrimitiveSignatures.CloneOperation ? Array.Empty<double>() : snapshot.Values.GetTransform(index);
            if (analysis.Constructions[analysis.Constructions[index].Inputs[0]].Name != input
                || !MatchesEditedArguments(analysis, index, values, result, bindings, formulas))
                return null;

            if (operation == LuaPrimitiveSignatures.TransformOperation)
            {
                int reference = analysis.Constructions[index].PlacementReference;
                if (reference < 0 || snapshot.Model.Nodes[reference].Id != request.PlacementId
                    || snapshot.Values.GetSolid(index) == null)
                    return null;
            }

            if (!id.HasValue)
            {
                bool operand = Model.GetRole(inputId.Value) == ConstructionRole.Operand;
                bool clone = operation == LuaPrimitiveSignatures.CloneOperation;
                var expected = Model.ResultSolids.Select(node => node.Name)
                    .Where(existing => clone || existing != input);
                if (!operand || clone)
                    expected = expected.Append(name);
                if (!MatchesPublishedResults(snapshot, expected))
                    return null;
                if (operand && !MatchesOperandDerivation(snapshot, inputId.Value, name, clone))
                    return null;
            }
            return new Change(text, snapshot, name, result);
        }

        private bool MatchesOperandDerivation(LuaConstructionSnapshot candidate, Guid input, string name, bool clone)
        {
            // Validate every pre-existing solid and its dependencies. New
            // parameter locals for the transform are allowed. Appending a
            // transform redirects the original binding's consumers to the
            // new terminal, including shared cutters and derived copies.
            var nodes = candidate.Model.Nodes.Where(node => node.Output == ConstructionOutput.Solid).ToArray();
            var oldSolids = Model.Nodes.Where(node => node.Output == ConstructionOutput.Solid).ToArray();
            if (nodes.Length != oldSolids.Length + 1)
                return false;
            var byId = nodes.ToDictionary(node => node.Id);
            foreach (var old in oldSolids)
            {
                if (!byId.TryGetValue(old.Id, out var updated) || old.Operation != updated.Operation)
                    return false;
                var expected = old.Inputs.Select(reference => !clone && reference.NodeId == input
                    ? name : Model.GetNode(reference.NodeId).Name);
                if (!expected.SequenceEqual(updated.Inputs.Select(reference => candidate.Model.GetNode(reference.NodeId).Name)))
                    return false;
            }
            return true;
        }

        private (bool Inline, int Offset, LuaSolidAddition[] Additions) DerivedInsertion(Guid inputId, string operation)
        {
            var publication = _snapshot.Analysis.Publication;
            int inputIndex = _snapshot.IndexOf(inputId);
            var sourceBody = _snapshot.EntryFor(inputId);
            bool replaces = LuaPrimitiveSignatures.IsTransform(operation);
            var additions = replaces && publication.GeometryName != null
                ? _snapshot.Analysis.Additions.Where(add => add.GeometryOffset == publication.GeometryOffset
                    && add.Body == inputIndex && add.Start < publication.Offset).ToArray()
                : Array.Empty<LuaSolidAddition>();
            bool inline = replaces && SupportsInlineTransform(sourceBody)
                && (Model.GetRole(inputId) == ConstructionRole.Operand
                    ? CanTransformOperandInline(inputId, sourceBody)
                    : !_snapshot.Analysis.OtherReferences.Contains(inputIndex)
                        && _snapshot.Analysis.Additions.Count(add => add.Body == inputIndex) == additions.Length);
            int offset = inline ? sourceBody.DeclarationStart : additions.Length > 0
                ? additions.Min(add => add.Start) : publication.SolidOffset;
            if (!inline && sourceBody.Start + sourceBody.Length > offset)
                offset = publication.Offset;

            return (inline, offset, additions);
        }

        internal IEnumerable<(Guid Id, string Name, double[] Values)> TransformPlacementChoices(string source, Guid? target, Guid? input)
        {
            if (!IsCurrent(source))
                yield break;
            int[] visible;
            if (target.HasValue)
            {
                var entry = _snapshot.EditableEntryFor(target.Value);
                if (entry?.Operation != LuaPrimitiveSignatures.TransformOperation)
                    yield break;
                visible = entry.VisiblePlacements;
            }
            else
            {
                if (!input.HasValue || _snapshot.EditableEntryFor(input.Value)?.Output != ConstructionOutput.Solid
                    || _snapshot.Analysis.Publication == null)
                    yield break;
                var entry = _snapshot.EntryFor(input.Value);
                var (inline, offset, additions) = DerivedInsertion(input.Value, LuaPrimitiveSignatures.TransformOperation);
                visible = inline ? entry.VisiblePlacements
                    : additions.FirstOrDefault(add => add.Start == offset)?.VisiblePlacements
                        ?? (offset == _snapshot.Analysis.Publication.SolidOffset ? _snapshot.Analysis.Publication.VisiblePlacements : null);
            }

            foreach (int index in visible ?? Array.Empty<int>())
            {
                var node = Model.Nodes[index];
                var values = _snapshot.Values.GetPlacement(index);
                bool current = target.HasValue && _snapshot.EntryFor(target.Value).PlacementReference == index;
                if (values != null && (current || _snapshot.EditableEntryFor(node.Id) != null))
                    yield return (node.Id, _snapshot.Analysis.Constructions[index].SolidName, values);
            }
        }

        private bool TryTransformPlacement(ConstructionEditRequest request, out LuaConstruction placement)
        {
            placement = null;
            if (!request.PlacementId.HasValue || !TransformPlacementChoices(request.Source, request.TargetId, request.InputId)
                .Any(choice => choice.Id == request.PlacementId.Value))
                return false;
            placement = _snapshot.EntryFor(request.PlacementId.Value);
            return true;
        }

        private string CreateDerived(string source, string operation, Guid inputId, double[] values,
            StyleParameterOption[] bindings, string[] formulas, out string name, ref string error, string placementName = null)
        {
            var publication = _snapshot.Analysis.Publication;
            var sourceBody = _snapshot.EntryFor(inputId);
            bool replaces = LuaPrimitiveSignatures.IsTransform(operation);
            var (inline, offset, additions) = DerivedInsertion(inputId, operation);

            var occupied = new HashSet<string>(_snapshot.Analysis.Identifiers, StringComparer.Ordinal);
            name = inline ? LuaPrimitiveSignatures.InlineActionName(sourceBody.SolidName, operation, sourceBody.InlineOrdinal + 1)
                : LuaTextEdits.GetIndexedName(occupied, operation.ToLowerInvariant() + "_", 1);
            if (replaces && !inline && Model.GetDependents(inputId).Any(dependent => _snapshot.EntryFor(dependent.Id).Start >= offset))
                return null;
            var locals = new LuaParameterLocals(_snapshot.Analysis, offset, sourceBody.ParameterScopeOffset);
            var references = ResolvePrimitiveExpressions(bindings, formulas, locals, offset, ref error, operation);
            if (references == null)
                return null;
            string method = operation == LuaPrimitiveSignatures.TransformOperation
                ? $":Transform({placementName}:GetMatrix())" : PrimitiveLuaEdit.ActionMethod(operation, values, references);
            if (inline)
                return locals.InsertDeclarations(source.Insert(sourceBody.Start + sourceBody.Length, method));

            string declaration = $"local {name} = {sourceBody.SolidName}{method}";

            if (additions.Length > 0)
            {
                string newName = name;
                string edited = LuaTextEdits.Apply(source, additions.Select(add => (add.BodyOffset, sourceBody.SolidName.Length, newName)));
                return locals.InsertDeclarations(LuaTextEdits.InsertLines(edited, offset, new[] { declaration }));
            }

            var target = new LuaPublication(publication.Offset, offset, publication.GeometryName, publication.AvailableSolids);
            return locals.InsertDeclarations(PrimitiveLuaEdit.Publish(source, target,
                Model.ResultSolids.Where(node => !replaces || node.Id != inputId).Select(node => _snapshot.EntryFor(node.Id).SolidName), occupied, declaration, name));
        }
    }
}
