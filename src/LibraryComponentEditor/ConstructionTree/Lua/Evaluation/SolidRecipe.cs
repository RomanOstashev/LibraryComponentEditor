using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed class SolidRecipe
    {
        internal SolidRecipe(string operation, double[] values, IReadOnlyList<(string Operation, double[] Values)> steps, IReadOnlyList<SolidRecipe> operands = null, double[] placement = null)
        {
            Operation = operation;
            Values = values;
            Steps = steps;
            Operands = operands ?? Array.Empty<SolidRecipe>();
            Placement = placement;
            ExplicitTangentVisibility = Steps.LastOrDefault(step => step.Operation == LuaPrimitiveSignatures.TangentEdgesOperation).Values is double[] flag
                ? (bool?)(flag[0] != 0) : null;
            MayHaveHiddenTangentEdges = ExplicitTangentVisibility.HasValue ? !ExplicitTangentVisibility.Value
                : Operands.Any(operand => operand.MayHaveHiddenTangentEdges);
        }

        // A Boolean without an explicit output flag inherits the visibility
        // of existing seam fragments; newly created seams start visible.
        internal bool? ExplicitTangentVisibility { get; }
        internal bool MayHaveHiddenTangentEdges { get; }
        // This is the explicit/default STDL flag, not the evaluated seam state.
        internal bool ShowTangentEdges => ExplicitTangentVisibility ?? true;

        internal IReadOnlyList<SolidRecipe> Operands { get; }
        internal string Operation { get; }
        internal double[] Placement { get; }
        internal double[] Values { get; }
        internal IReadOnlyList<(string Operation, double[] Values)> Steps { get; }
    }
}
