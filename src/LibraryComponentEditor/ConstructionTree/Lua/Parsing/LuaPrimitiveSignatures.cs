using System;
using System.Collections.Generic;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static class LuaPrimitiveSignatures
    {
        internal const string BlockOperation = "CreateBlock";
        internal const string CylinderOperation = "CreateRightCircularCylinder";
        internal static bool HasEditablePlacement(string operation) => operation == BlockOperation || operation == CylinderOperation;

        private static readonly string[] Block = { "xSize", "ySize", "zSize" };
        private static readonly string[] Sphere = { "radius" };
        private static readonly string[] Cylinder = { "radius", "height" };
        internal static readonly IReadOnlyList<string> PlacementPoint = new[] { "point.x", "point.y", "point.z" };

        internal static IReadOnlyList<string> Dimensions(string operation)
        {
            switch (operation)
            {
                case BlockOperation: return Block;
                case "CreateSphere": return Sphere;
                case CylinderOperation: return Cylinder;
                default: return Array.Empty<string>();
            }
        }
    }
}
