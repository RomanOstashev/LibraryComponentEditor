using System;
using System.Collections.Generic;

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

        internal IReadOnlyList<SolidRecipe> Operands { get; }
        internal string Operation { get; }
        internal double[] Placement { get; }
        internal double[] Values { get; }
        internal IReadOnlyList<(string Operation, double[] Values)> Steps { get; }
    }
}
