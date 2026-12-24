using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed class PlacementChoice
    {
        internal PlacementChoice(Guid? id, string name, double[] values)
        { Id = id; Name = name; Values = values; }
        public string Name { get; }
        public Guid? Id { get; }
        internal double[] Values { get; }
    }

    internal sealed partial class ConstructionDraft
    {
        internal bool IsPlacementBasis => Operation == LuaPrimitiveSignatures.PlacementOperation;
        internal bool SupportsNamedPlacement => LuaPrimitiveSignatures.SupportsNamedPlacement(Operation);
        internal Guid? PlacementId { get; private set; }
        private Guid? _initialPlacementId;
        private DraftField[] _ownOriginFields;
        internal bool HasPlacementBindingChange => PlacementId != _initialPlacementId;
        internal PlacementChoice[] PlacementChoices { get; private set; } = Array.Empty<PlacementChoice>();
        internal double[] SelectedPlacement => PlacementChoices.FirstOrDefault(choice => choice.Id.HasValue && choice.Id == PlacementId)?.Values;

        internal void SetInitialPlacement(Guid? id) => PlacementId = _initialPlacementId = id;

        internal void ConfigurePlacements(IEnumerable<(Guid Id, string Name, double[] Values)> choices)
        {
            if (!SupportsNamedPlacement)
                return;
            PlacementChoices = new[] { new PlacementChoice(null, "Собственное начало", null) }
                .Concat(choices.Select(choice => new PlacementChoice(choice.Id, choice.Name, choice.Values))).ToArray();
        }

        internal bool ChoosePlacement(PlacementChoice choice)
        {
            if (!SupportsNamedPlacement || choice == null || !PlacementChoices.Contains(choice) || choice.Id == PlacementId)
                return false;
            double[] previous = SelectedPlacement;
            var fields = Fields.ToArray();
            if (!PlacementId.HasValue)
                _ownOriginFields = fields.Skip(OriginIndex).ToArray();
            PlacementId = choice.Id;
            if (!choice.Id.HasValue && _ownOriginFields != null)
                Array.Copy(_ownOriginFields, 0, fields, OriginIndex, 3);
            else
                for (int i = 0; i < 3; i++)
                {
                    var old = fields[OriginIndex + i];
                    double value = choice.Values?[i] ?? previous?[i] ?? (old.TryRead(null, out double current) ? current : 0);
                    fields[OriginIndex + i] = new DraftField(old.Label, value, 0, false, choice.Id.HasValue, !choice.Id.HasValue, null, null);
                }
            Fields = Array.AsReadOnly(fields);
            return true;
        }

        internal void SetBasisPreset(int index)
        {
            if (!IsPlacementBasis || index < 0 || index >= PlacementBasis.PresetCount || Fields.Skip(3).Any(field => field.IsInputReadOnly))
                return;
            double[] axes = PlacementBasis.DirectionsForPreset(index);
            for (int i = 0; i < axes.Length; i++)
                Fields[3 + i].SetDeferredLiteral(axes[i]);
        }
    }
}
