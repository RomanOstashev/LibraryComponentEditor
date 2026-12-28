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
        }

        // STDL defaults to showing all edges; the last explicit flag applies
        // to the current body version. Clones preserve their input recipe.
        internal bool ShowTangentEdges => Steps.LastOrDefault(step => step.Operation == LuaPrimitiveSignatures.TangentEdgesOperation).Values is double[] flag
            ? flag[0] != 0 : true;

        internal IReadOnlyList<SolidRecipe> Operands { get; }
        internal string Operation { get; }
        internal double[] Placement { get; }
        internal double[] Values { get; }
        internal IReadOnlyList<(string Operation, double[] Values)> Steps { get; }
    }
}
