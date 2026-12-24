using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        internal IEnumerable<(Guid Id, string Name, double[] Values)> PlacementChoices(string source, Guid? target)
        {
            if (!IsCurrent(source))
                yield break;
            foreach (int index in VisiblePlacements(target))
            {
                var node = Model.Nodes[index];
                var values = _snapshot.Values.GetPlacement(index);
                bool current = target.HasValue && _snapshot.EditableEntryFor(target.Value)?.PlacementReference == index;
                // A shadowed/repeated declaration can be the already-resolved basis of this
                // body. Keep it as a preview choice, but never offer it for a new binding.
                if (values != null && (current || _snapshot.EditableEntryFor(node.Id) != null))
                    yield return (node.Id, node.Name, values);
            }
        }

        private int[] VisiblePlacements(Guid? target) =>
            (target.HasValue ? _snapshot.EditableEntryFor(target.Value)?.VisiblePlacements
                : _snapshot.Analysis.Publication?.VisiblePlacements) ?? Array.Empty<int>();

        private bool TryPlacementName(ConstructionEditRequest request, out string name)
        {
            name = null;
            if (!request.PlacementId.HasValue || !LuaPrimitiveSignatures.SupportsNamedPlacement(request.Operation))
                return false;
            var placement = _snapshot.EditableEntryFor(request.PlacementId.Value);
            if (placement?.Operation != LuaPrimitiveSignatures.PlacementOperation)
                return false;
            int index = _snapshot.IndexOf(request.PlacementId.Value);
            if (!VisiblePlacements(request.TargetId).Contains(index) || _snapshot.Values.GetPlacement(index) == null)
                return false;
            name = placement.Name;
            return true;
        }

        private bool MatchesPlacementBinding(ConstructionEditRequest request, LuaAnalysis analysis, int index)
        {
            if (!request.ChangePlacementBinding && request.TargetId.HasValue)
                return true; // source spans for the old reference are untouched
            var entry = analysis.Constructions[index];
            if (!request.PlacementId.HasValue)
                return entry.PlacementReference < 0;
            var expected = _snapshot.EditableEntryFor(request.PlacementId.Value);
            return expected != null && entry.PlacementReference >= 0
                && analysis.Constructions[entry.PlacementReference].Name == expected.Name;
        }

        private Change PreparePlacement(ConstructionEditRequest request, out string error)
        {
            error = "Система координат: проверьте начало и ненулевые непараллельные векторы X и Z.";
            if (!IsCurrent(request.Source) || !HasValidEditArguments(request.Values, request.Bindings, PlacementBasis.ValueCount)
                || request.LiteralOverrides != null && request.LiteralOverrides.Length != PlacementBasis.ValueCount)
                return null;
            string name, text;
            var values = request.Values;
            if (!request.TargetId.HasValue)
            {
                var publication = _snapshot.Analysis.Publication;
                if (publication == null)
                    return null;
                int offset = publication.SolidOffset;
                name = LuaTextEdits.GetIndexedName(new HashSet<string>(_snapshot.Analysis.Identifiers, StringComparer.Ordinal), "placement_", 1);
                var locals = new LuaParameterLocals(_snapshot.Analysis, offset, 0);
                var references = ResolvePrimitiveExpressions(request.Bindings, request.Formulas, locals, offset, ref error, request.Operation);
                if (references == null)
                    return null;
                string Triple(int start) => string.Join(", ", Enumerable.Range(start, 3).Select(i => PrimitiveLuaEdit.Argument(values[i], references[i])));
                text = locals.InsertDeclarations(LuaTextEdits.InsertLines(request.Source, offset,
                    new[] { $"local {name} = Placement3D(Point3D({Triple(0)}), Vector3D({Triple(3)}), Vector3D({Triple(6)}))" }));
            }
            else
            {
                var entry = _snapshot.EditableEntryFor(request.TargetId.Value);
                if (entry?.Operation != request.Operation)
                    return null;
                name = entry.Name;
                var before = _snapshot.Values.GetPlacement(_snapshot.IndexOf(request.TargetId.Value));
                if (before == null)
                    return null;
                var locals = new LuaParameterLocals(_snapshot.Analysis, entry.Start, entry.ParameterScopeOffset);
                var references = ResolvePrimitiveExpressions(request.Bindings, request.Formulas, locals, entry.Start, ref error, request.Operation);
                if (references == null)
                    return null;
                // The auxiliary has nine numeric source spans and no optional placement.
                var candidate = PrimitiveLuaEdit.Edit(request.Source, entry, values.Length, before, values, references, literalOverrides: request.LiteralOverrides);
                if (candidate == null)
                    return null;
                text = locals.InsertDeclarations(candidate);
            }

            var snapshot = AnalyzeEditedConstruction(text, name, request.Operation, out int index, ref error);
            if (snapshot == null)
                return null;
            var result = snapshot.Values.GetPlacement(index);
            if (!MatchesEditedArguments(snapshot.Analysis, index, values, result, request.Bindings, request.Formulas)
                || !MatchesPublishedResults(snapshot, Model.ResultSolids.Select(node => node.Name)))
                return null;
            return new Change(text, snapshot, name, result);
        }
    }
}
