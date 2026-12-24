using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static class LuaPrimitiveSignatures
    {
        internal const string BlockOperation = "CreateBlock";
        internal const string CylinderOperation = "CreateRightCircularCylinder";
        internal const string EllipticalCylinderOperation = "CreateRightEllipticalCylinder";
        internal const string SphereOperation = "CreateSphere";
        internal const string ConeOperation = "CreateRightCircularCone";
        internal const string PyramidOperation = "CreateRectangularPyramid";
        internal const string ShiftOperation = "Shift";
        internal const string RotateOperation = "Rotate";
        internal const string CloneOperation = "Clone";
        internal const string SubtractOperation = "Subtract";
        internal const string UniteOperation = "Unite";
        internal const string IntersectOperation = "Intersect";

        internal static bool IsBoolean(string operation) => operation == SubtractOperation || operation == UniteOperation || operation == IntersectOperation;
        internal static bool ValidBooleanCount(string operation, int count) =>
            operation == UniteOperation ? count >= 2 : IsBoolean(operation) && count == 2;

        internal static string InlineActionName(string owner, string operation, int ordinal) => $"{owner}:{operation}:{ordinal}";

        internal static bool IsRotationExpression(string operation, int index) => operation == RotateOperation && index >= 3;
        internal static bool IsAngle(string operation, int index) => operation == RotateOperation && index == 6;

        internal static bool IsTransform(string operation) => operation == ShiftOperation || operation == RotateOperation;
        internal static bool HasEditableArguments(string operation) => HasEditablePlacement(operation) || IsTransform(operation);
        internal static int TransformCount(string operation) => operation == RotateOperation ? 7 : operation == ShiftOperation ? 3 : 0;

        internal static bool UsesCenterPoint(string operation) => operation == SphereOperation;
        internal static bool IsCylinder(string operation) => operation == CylinderOperation || operation == EllipticalCylinderOperation;
        internal static bool SameConstructionKind(string first, string second) =>
            first == second || IsCylinder(first) && IsCylinder(second);

        // A circle supplies both semi-axes; collapsing to a circle retains only X.
        internal static T[] CylinderArgumentsForBase<T>(IReadOnlyList<T> arguments, string operation) =>
            operation == EllipticalCylinderOperation ? new[] { arguments[0] }.Concat(arguments).ToArray()
                : new[] { arguments[0] }.Concat(arguments.Skip(2)).ToArray();

        internal static bool HasCircularBase(string operation) => operation == CylinderOperation || operation == ConeOperation;
        internal static bool HasEditablePlacement(string operation) =>
            operation == BlockOperation || operation == ConeOperation || operation == PyramidOperation || IsCylinder(operation) || UsesCenterPoint(operation);

        private static readonly string[] Block = { "xSize", "ySize", "zSize" };
        private static readonly string[] Pyramid = { "width", "depth", "height" };
        private static readonly string[] Sphere = { "radius" };
        private static readonly string[] RadiusHeight = { "radius", "height" };
        private static readonly string[] EllipticalCylinder = { "radiusX", "radiusY", "height" };
        internal static readonly IReadOnlyList<string> ShiftArguments = new[] { "dx", "dy", "dz" };
        internal static readonly IReadOnlyList<string> PlacementPoint = new[] { "point.x", "point.y", "point.z" };

        internal static IReadOnlyList<string> Dimensions(string operation)
        {
            switch (operation)
            {
                case BlockOperation: return Block;
                case PyramidOperation: return Pyramid;
                case SphereOperation: return Sphere;
                case CylinderOperation:
                case ConeOperation: return RadiusHeight;
                case EllipticalCylinderOperation: return EllipticalCylinder;
                default: return Array.Empty<string>();
            }
        }
    }
}
