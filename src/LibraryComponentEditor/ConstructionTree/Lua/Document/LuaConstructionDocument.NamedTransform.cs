using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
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

    }
}
