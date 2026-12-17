using System.Collections.Generic;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed class SolidRecipe
    {
        internal SolidRecipe(string operation, double[] values, IReadOnlyList<(string Operation, double[] Values)> steps)
        {
            Operation = operation;
            Values = values;
            Steps = steps;
        }

        internal string Operation { get; }
        internal double[] Values { get; }
        internal IReadOnlyList<(string Operation, double[] Values)> Steps { get; }
    }
}
