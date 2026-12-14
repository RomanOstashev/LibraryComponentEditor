using System;
using System.Collections.Generic;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static class LuaPrimitiveSignatures
    {
        private static readonly string[] Block = { "xSize", "ySize", "zSize" };
        private static readonly string[] Sphere = { "radius" };
        private static readonly string[] Cylinder = { "radius", "height" };
        internal static readonly IReadOnlyList<string> PlacementPoint = new[] { "point.x", "point.y", "point.z" };

        internal static IReadOnlyList<string> Dimensions(string operation)
        {
            switch (operation)
            {
                case "CreateBlock": return Block;
                case "CreateSphere": return Sphere;
                case "CreateRightCircularCylinder": return Cylinder;
                default: return Array.Empty<string>();
            }
        }
    }
}
