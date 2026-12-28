using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        internal IEnumerable<(Guid Id, string Name, double[] Values)> TransformPlacementChoices(string source, Guid? target, Guid? input) =>
            TransformPlacementPlans(source, target, input).Select(plan => (plan.Id, plan.Name, plan.Values));

        // The choice carries its insertion plan so applicability and actual
        // source generation cannot disagree (including shadowed frame names).
        private IEnumerable<(Guid Id, string Name, double[] Values, bool Separate)> TransformPlacementPlans(
            string source, Guid? target, Guid? input)
        {
            if (!IsCurrent(source))
                yield break;

            foreach (var candidate in TransformPlacementCandidates(target, input))
            {
                var node = Model.Nodes[candidate.Index];
                var values = _snapshot.Values.GetPlacement(candidate.Index);
                bool current = target.HasValue && _snapshot.EntryFor(target.Value).PlacementReference == candidate.Index;
                if (values != null && (current || _snapshot.EditableEntryFor(node.Id) != null))
                    yield return (node.Id, _snapshot.Analysis.Constructions[candidate.Index].SolidName, values, candidate.Separate);
            }
        }

        private IEnumerable<(int Index, bool Separate)> TransformPlacementCandidates(Guid? target, Guid? input)
        {
            if (target.HasValue)
            {
                var existing = _snapshot.EditableEntryFor(target.Value);
                if (existing?.Operation == LuaPrimitiveSignatures.TransformOperation)
                    foreach (int index in existing.VisiblePlacements ?? Array.Empty<int>())
                        yield return (index, false);
                yield break;
            }

            if (!input.HasValue || _snapshot.EditableEntryFor(input.Value)?.Output != ConstructionOutput.Solid
                || _snapshot.Analysis.Publication == null)
                yield break;
            var entry = _snapshot.EntryFor(input.Value);
            var insertion = DerivedInsertion(input.Value, LuaPrimitiveSignatures.TransformOperation);
            var primary = VisibleTransformPlacements(entry, insertion);
            foreach (int index in primary)
                yield return (index, false);

            // A Boolean's new inline support must not take away the frame
            // choices previously available before its publication. Offer
            // a separate method call only if it cannot rewrite a consumer
            // which should see the earlier physical version.
            if (insertion.Inline && LuaPrimitiveSignatures.IsBoolean(Model.GetNode(Model.SceneRoot(input.Value)).Operation))
            {
                var separate = DerivedInsertion(input.Value, LuaPrimitiveSignatures.TransformOperation, separate: true);
                if (CanDeriveSeparately(input.Value, separate.Offset))
                    foreach (int index in VisibleTransformPlacements(entry, separate).Except(primary))
                        yield return (index, true);
            }
        }

        private int[] VisibleTransformPlacements(LuaConstruction entry,
            (bool Inline, int Offset, LuaSolidAddition[] Additions) insertion) =>
            (insertion.Inline ? entry.VisiblePlacements
                : insertion.Additions.FirstOrDefault(add => add.Start == insertion.Offset)?.VisiblePlacements
                    ?? (insertion.Offset == _snapshot.Analysis.Publication.SolidOffset
                        ? _snapshot.Analysis.Publication.VisiblePlacements : null)) ?? Array.Empty<int>();

        private bool TryTransformPlacement(ConstructionEditRequest request, out LuaConstruction placement, out bool separate)
        {
            placement = null;
            separate = false;
            if (!request.PlacementId.HasValue)
                return false;

            foreach (var plan in TransformPlacementPlans(request.Source, request.TargetId, request.InputId))
            {
                if (plan.Id != request.PlacementId.Value)
                    continue;
                placement = _snapshot.EntryFor(plan.Id);
                separate = plan.Separate;
                return true;
            }
            return false;
        }
    }
}
