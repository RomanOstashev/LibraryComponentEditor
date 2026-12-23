using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        internal bool CanBoolean(string source, string operation, IReadOnlyList<Guid> operands)
        {
            if (!IsCurrent(source) || TrialActive || operands == null ||
                !LuaPrimitiveSignatures.ValidBooleanCount(operation, operands.Count) ||
                !Model.AreDistinctPhysicalBodies(operands) || _snapshot.Analysis.Publication == null)
                return false;
            var publication = _snapshot.Analysis.Publication;
            if (publication.ShadowedGlobals?.Contains(operation) == true)
                return false;
            return operands.All(id => Model.GetRole(id) != ConstructionRole.Unpublished && HasAvailableBooleanBinding(id));
        }

        // New operations and replacement of saved operands both require an
        // evaluated, editable solid whose Lua binding is still valid at publication.
        // The operation-specific scope/role restrictions are checked separately.
        private bool HasAvailableBooleanBinding(Guid id)
        {
            var entry = _snapshot.EditableEntryFor(id);
            return entry?.Output == ConstructionOutput.Solid &&
                _snapshot.Analysis.Publication.AvailableSolids.Contains(entry.SolidName) &&
                !Model.HasOtherBooleanVersion(id) &&
                _snapshot.Values.GetSolid(_snapshot.IndexOf(id)) != null &&
                !Model.Nodes.Any(node => node.Id != id && node.LuaName == entry.SolidName &&
                    node.Source.Start >= entry.Start + entry.Length);
        }

        private IEnumerable<(int Start, int Length, string Text)> RemoveBooleanOperandPublications(
            string source, IEnumerable<Guid> operands)
        {
            var publication = _snapshot.Analysis.Publication;
            var indexes = new HashSet<int>(operands.Select(_snapshot.IndexOf));
            string newline = LuaTextEdits.NewlineFor(source);
            return _snapshot.Analysis.Additions.Where(add => add.GeometryOffset == publication.GeometryOffset &&
                add.Start < publication.Offset && indexes.Contains(add.Body)).Select(add =>
                ConstructionLuaRemoval.ReplaceStatement(source, add.Start, add.Length, add.Comments,
                    Array.Empty<string>(), newline));
        }

        // The entire edit round-trips before committing. Only publication calls for the selected
        // operands are removed; declarations and unrelated source are retained.
        private Change PrepareBoolean(ConstructionEditRequest request, out string error)
        {
            error = "Выберите разные доступные тела в актуальной геометрии.";
            var operands = request.Operands;
            if (request.TargetId.HasValue || !CanBoolean(request.Source, request.Operation, operands))
                return null;

            var source = request.Source;
            var analysis = _snapshot.Analysis;
            var publication = analysis.Publication;
            var names = operands.Select(id => _snapshot.EntryFor(id).SolidName).ToArray();
            if (names.Distinct(StringComparer.Ordinal).Count() != names.Length)
                return null;
            var occupied = new HashSet<string>(analysis.Identifiers, StringComparer.Ordinal);
            var name = LuaTextEdits.GetIndexedName(occupied, request.Operation.ToLowerInvariant() + "_", 1);
            string declaration = $"local {name} = {request.Operation}({BooleanArguments(names)})";
            var remaining = Model.ResultSolids.Where(node => !operands.Contains(node.Id)).ToArray();
            string updated;
            if (publication.GeometryName == null)
                updated = PrimitiveLuaEdit.Publish(source, publication, remaining.Select(node => node.LuaName), occupied, declaration, name);
            else
            {
                updated = LuaTextEdits.InsertLines(source, publication.Offset,
                    new[] { declaration, LuaTextEdits.AddSolid(publication.GeometryName, name) });
                updated = LuaTextEdits.Apply(updated, RemoveBooleanOperandPublications(source, operands));
            }
            var snapshot = AnalyzeEditedConstruction(updated, name, request.Operation, out int index, ref error);
            if (snapshot == null || snapshot.Values.GetSolid(index) == null)
                return null;

            var result = snapshot.Analysis.Constructions[index];
            var expected = remaining.Select(node => node.Name).Append(name).OrderBy(n => n, StringComparer.Ordinal);
            if (!result.Inputs.Select(input => snapshot.Analysis.Constructions[input].SolidName).SequenceEqual(names) ||
                !expected.SequenceEqual(snapshot.Model.ResultSolids.Select(node => node.Name).OrderBy(n => n, StringComparer.Ordinal)) ||
                snapshot.Analysis.Additions.Count(add => add.Body == index && add.GeometryOffset == snapshot.Analysis.Publication?.GeometryOffset) != 1)
                return null;

            return new Change(updated, snapshot, name, Array.Empty<double>());
        }

        private static string BooleanArguments(string[] names) =>
            names.Length == 2 ? string.Join(", ", names) : "{" + string.Join(", ", names) + "}";
    }
}
