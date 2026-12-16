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
            if (entry?.Output != ConstructionOutput.Solid || publication == null
                || !publication.AvailableSolids.Contains(entry.Name))
                return false;

            return Model.GetRole(id) == ConstructionRole.Result
                && (operation == LuaPrimitiveSignatures.CloneOperation
                    || LuaPrimitiveSignatures.IsTransform(operation) && _snapshot.Values.GetSolid(_snapshot.IndexOf(id)) != null);
        }

        private Change PrepareDerived(string source, string operation, Guid? id, Guid? inputId, double[] values,
            StyleParameterOption[] bindings, string[] formulas, out string error)
        {
            error = "Для этого построения не удалось безопасно записать операцию в Lua.";
            if (!IsCurrent(source) || values.Length != LuaPrimitiveSignatures.TransformCount(operation)
                || bindings.Length != values.Length || values.Any(value => double.IsNaN(value) || double.IsInfinity(value)))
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
                var locals = new LuaParameterLocals(_snapshot.Analysis, entry.Start, entry.ParameterScopeOffset);
                var references = ResolvePrimitiveExpressions(bindings, formulas, locals, entry.Start, ref error);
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
            if (text == null)
                return null;

            var analysis = _parser.Analyze(text);
            int index = Array.FindIndex(analysis.Constructions, entry => entry.Name == name && entry.Operation == operation);
            if (analysis.Diagnostic != null || index < 0)
            {
                error = analysis.Diagnostic ?? error;
                return null;
            }

            var snapshot = CreateSnapshot(analysis);
            var result = operation == LuaPrimitiveSignatures.CloneOperation ? Array.Empty<double>() : snapshot.Values.GetTransform(index);
            if (snapshot.Values.FormulaDiagnostic != null)
            {
                error = snapshot.Values.FormulaDiagnostic;
                return null;
            }
            if (analysis.Constructions[analysis.Constructions[index].Inputs[0]].Name != input
                || result == null || values.Where((value, i) => formulas?[i] == null && value != result[i]).Any()
                || !MatchesParameterBindings(analysis, index, bindings))
                return null;

            if (!id.HasValue)
            {
                var expected = Model.ResultSolids.Select(node => node.Name)
                    .Where(existing => operation == LuaPrimitiveSignatures.CloneOperation || existing != input).Append(name);
                if (!expected.OrderBy(value => value, StringComparer.Ordinal).SequenceEqual(
                    snapshot.Model.ResultSolids.Select(node => node.Name).OrderBy(value => value, StringComparer.Ordinal)))
                    return null;
            }
            return new Change(text, snapshot, name, result);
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
            int offset = additions.Length > 0
                ? Math.Min(publication.SolidOffset, additions.Min(add => add.Start))
                : publication.SolidOffset;
            if (sourceBody.Start + sourceBody.Length > offset)
                offset = additions.Length > 0 ? additions.Min(add => add.Start) : publication.Offset;

            var occupied = new HashSet<string>(_snapshot.Analysis.Identifiers, StringComparer.Ordinal);
            name = LuaTextEdits.GetIndexedName(occupied, operation.ToLowerInvariant() + "_", 1);
            var locals = new LuaParameterLocals(_snapshot.Analysis, offset, sourceBody.ParameterScopeOffset);
            var references = ResolvePrimitiveExpressions(bindings, formulas, locals, offset, ref error);
            if (references == null)
                return null;
            var args = values.Select((value, i) => PrimitiveLuaEdit.Argument(value, references[i])).ToArray();
            // A private copy or a previous transform can be updated in place if Lua never reads it again.
            bool privateBody = sourceBody.Operation == LuaPrimitiveSignatures.CloneOperation
                || LuaPrimitiveSignatures.IsTransform(sourceBody.Operation);
            bool direct = replaces && privateBody && !_snapshot.Analysis.OtherReferences.Contains(inputIndex)
                && _snapshot.Analysis.Additions.Count(add => add.Body == inputIndex) == additions.Length;
            string expression = sourceBody.Name + (direct ? "" : ":Clone()");
            if (operation == LuaPrimitiveSignatures.ShiftOperation)
                expression += $":Shift({string.Join(", ", args)})";
            else if (operation == LuaPrimitiveSignatures.RotateOperation)
                expression += $":Rotate(Axis3D(Point3D({string.Join(", ", args.Take(3))}), "
                    + $"Vector3D({string.Join(", ", args.Skip(3).Take(3))})), math.rad({args[6]}))";
            string declaration = $"local {name} = {expression}";

            if (additions.Length > 0)
            {
                string newName = name;
                string edited = LuaTextEdits.Apply(source, additions.Select(add => (add.BodyOffset, sourceBody.Name.Length, newName)));
                return locals.InsertDeclarations(LuaTextEdits.InsertLines(edited, offset, new[] { declaration }));
            }

            var target = new LuaPublication(publication.Offset, offset, publication.GeometryName, publication.AvailableSolids);
            return locals.InsertDeclarations(PrimitiveLuaEdit.Publish(source, target,
                Model.ResultSolids.Where(node => !replaces || node.Id != inputId), occupied, declaration, name));
        }
    }
}
