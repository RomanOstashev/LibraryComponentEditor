using System;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    [Flags]
    internal enum StyleFeatures
    {
        None = 0,
        Conditional = 1,
        Symbol = 2,
        Insulation = 4,
        ExplicitPortRole = 8
    }
}
