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
                return CanDeriveBasis(id, entry, operation);
            if (entry?.Output != ConstructionOutput.Solid || publication == null
                || !publication.AvailableSolids.Contains(entry.SolidName))
                return false;

            bool clone = operation == LuaPrimitiveSignatures.CloneOperation;
            bool transform = LuaPrimitiveSignatures.IsTransform(operation);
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
            if (!IsCurrent(source) || !HasValidEditArguments(values, bindings, LuaPrimitiveSignatures.TransformCount(operation)))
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
                var locals = new LuaParameterLocals(_snapshot.Analysis, entry.DeclarationStart, entry.ParameterScopeOffset);
                var references = ResolvePrimitiveExpressions(bindings, formulas, locals, entry.DeclarationStart, ref error, operation);
                if (references == null)
                    return null;
                text = locals.InsertDeclarations(PrimitiveLuaEdit.Edit(source, entry, values.Length, previous, values, references));
            }
            else
            {
                if (!inputId.HasValue || !CanDerive(source, inputId.Value, operation))
                    return null;
                input = Model.GetNode(inputId.Value).Name;
                text = CreateDerived(source, operation, inputId.Value, values, bindings, formulas, out name, ref error);
            }
            var snapshot = AnalyzeEditedConstruction(text, name, operation, out int index, ref error);
            if (snapshot == null)
                return null;

            var analysis = snapshot.Analysis;
            var result = operation == LuaPrimitiveSignatures.CloneOperation ? Array.Empty<double>() : snapshot.Values.GetTransform(index);
            if (analysis.Constructions[analysis.Constructions[index].Inputs[0]].Name != input
                || !MatchesEditedArguments(analysis, index, values, result, bindings, formulas))
                return null;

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

        private string CreateDerived(string source, string operation, Guid inputId, double[] values,
            StyleParameterOption[] bindings, string[] formulas, out string name, ref string error)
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

            var occupied = new HashSet<string>(_snapshot.Analysis.Identifiers, StringComparer.Ordinal);
            name = inline ? LuaPrimitiveSignatures.InlineActionName(sourceBody.SolidName, operation, sourceBody.InlineOrdinal + 1)
                : LuaTextEdits.GetIndexedName(occupied, operation.ToLowerInvariant() + "_", 1);
            if (replaces && !inline && Model.GetDependents(inputId).Any(dependent => _snapshot.EntryFor(dependent.Id).Start >= offset))
                return null;
            var locals = new LuaParameterLocals(_snapshot.Analysis, offset, sourceBody.ParameterScopeOffset);
            var references = ResolvePrimitiveExpressions(bindings, formulas, locals, offset, ref error, operation);
            if (references == null)
                return null;
            var args = values.Select((value, i) => PrimitiveLuaEdit.Argument(value, references[i])).ToArray();
            string method = operation == LuaPrimitiveSignatures.ShiftOperation
                ? $":Shift({string.Join(", ", args)})"
                : operation == LuaPrimitiveSignatures.RotateOperation
                    ? $":Rotate(Axis3D(Point3D({string.Join(", ", args.Take(3))}), "
                        + $"Vector3D({string.Join(", ", args.Skip(3).Take(3))})), math.rad({args[6]}))"
                    : ":Clone()";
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
