using System;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    // Preview and save consume the same snapshot of the draft against the same source.
    internal readonly struct ConstructionEditRequest
    {
        internal ConstructionEditRequest(string source, string operation, Guid? targetId, double[] values,
            StyleParameterOption[] bindings, string[] formulas = null, Guid? inputId = null, bool forcePlacement = false, Guid[] operands = null, string parameterSnapshot = null, int[] prismVertexMap = null, bool[] literalOverrides = null, Guid? placementId = null, bool changePlacementBinding = false)
        {
            Source = source;
            Operation = operation;
            TargetId = targetId;
            Values = values;
            Bindings = bindings;
            Formulas = formulas;
            InputId = inputId;
            ForcePlacement = forcePlacement;
            Operands = operands == null ? Array.Empty<Guid>() : (Guid[])operands.Clone();
            ParameterSnapshot = parameterSnapshot;
            PrismVertexMap = prismVertexMap == null ? null : (int[])prismVertexMap.Clone();
            LiteralOverrides = literalOverrides == null ? null : (bool[])literalOverrides.Clone();
            PlacementId = placementId;
            ChangePlacementBinding = changePlacementBinding;
        }

        internal Guid[] Operands { get; }
        internal int[] PrismVertexMap { get; }
        internal bool[] LiteralOverrides { get; }
        internal Guid? PlacementId { get; }
        internal bool ChangePlacementBinding { get; }
        internal string ParameterSnapshot { get; }
        internal string Source { get; }
        internal string Operation { get; }
        internal Guid? TargetId { get; }
        internal double[] Values { get; }
        internal StyleParameterOption[] Bindings { get; }
        internal string[] Formulas { get; }
        internal Guid? InputId { get; }
        internal bool ForcePlacement { get; }
    }
}
