using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed class PlacementChoice
    {
        internal PlacementChoice(Guid? id, string name, double[] values, bool legacy = false)
        { Id = id; Name = name; Values = values; IsLegacy = legacy; }
        public string Name { get; }
        public Guid? Id { get; }
        internal double[] Values { get; }
        internal bool IsLegacy { get; }
    }

    internal sealed partial class ConstructionDraft
    {
        internal bool IsPlacementBasis => Operation == LuaPrimitiveSignatures.PlacementOperation;
        internal bool IsNamedTransform => Operation == LuaPrimitiveSignatures.TransformOperation;
        internal bool SupportsNamedPlacement => LuaPrimitiveSignatures.SupportsNamedPlacement(Operation);
        internal bool CanChoosePlacementReference => SupportsNamedPlacement || IsNamedTransform;
        internal Guid? PlacementId { get; private set; }
        private Guid? _initialPlacementId;
        private DraftField[] _legacyOriginFields;
        private bool _initialLegacyOrigin;
        private bool _legacyOrigin;
        internal bool HasPlacementBindingChange => PlacementId != _initialPlacementId || _legacyOrigin != _initialLegacyOrigin;
        internal PlacementChoice[] PlacementChoices { get; private set; } = Array.Empty<PlacementChoice>();
        internal PlacementChoice CurrentPlacementChoice => PlacementChoices.FirstOrDefault(choice =>
            choice.Id == PlacementId && choice.IsLegacy == _legacyOrigin);
        internal double[] SelectedPlacement => PlacementId.HasValue ? CurrentPlacementChoice?.Values : null;

        internal void SetInitialPlacement(Guid? id) => PlacementId = _initialPlacementId = id;

        internal void ConfigurePlacements(IEnumerable<(Guid Id, string Name, double[] Values)> choices)
        {
            if (IsNamedTransform)
            {
                PlacementChoices = choices.Select(choice => new PlacementChoice(choice.Id, choice.Name, choice.Values)).ToArray();
                return;
            }
            if (!SupportsNamedPlacement)
                return;
            // Preserve a nontrivial inline frame unless the author changes
            // its binding. A literal world-identity placement is global too;
            // recognising it must not rewrite the existing Lua expression.
            _legacyOriginFields = !PlacementId.HasValue && TargetId.HasValue &&
                Fields.Skip(OriginIndex).Any(field => field.IsReadOnly || !field.TryRead(null, out double value) || value != 0)
                ? Fields.Skip(OriginIndex).ToArray() : null;
            _legacyOrigin = _initialLegacyOrigin = _legacyOriginFields != null;
            var options = new List<PlacementChoice> { new PlacementChoice(null, "Глобальные координаты", null) };
            if (_legacyOriginFields != null)
                options.Add(new PlacementChoice(null, "Встроенная СК (Lua)", null, legacy: true));
            options.AddRange(choices.Select(choice => new PlacementChoice(choice.Id, choice.Name, choice.Values)));
            PlacementChoices = options.ToArray();
        }

        internal bool ChoosePlacement(PlacementChoice choice)
        {
            if (!CanChoosePlacementReference || choice == null || !PlacementChoices.Contains(choice) || choice == CurrentPlacementChoice)
                return false;
            if (IsNamedTransform)
            {
                PlacementId = choice.Id;
                return true;
            }
            var fields = Fields.ToArray();
            PlacementId = choice.Id;
            _legacyOrigin = choice.IsLegacy;
            if (choice.IsLegacy)
                Array.Copy(_legacyOriginFields, 0, fields, OriginIndex, 3);
            else
                for (int i = 0; i < 3; i++)
                {
                    var old = fields[OriginIndex + i];
                    fields[OriginIndex + i] = new DraftField(old.Label, choice.Values?[i] ?? 0, 0,
                        false, true, false, null, null);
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
