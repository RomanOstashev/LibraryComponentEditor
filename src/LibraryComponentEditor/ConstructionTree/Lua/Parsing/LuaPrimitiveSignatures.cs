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
        internal const string PrismOperation = "CreateRightPrism";
        internal const string PlacementOperation = "Placement3D";
        internal const int MaxPrismVertices = 256;
        internal const string ShiftOperation = "Shift";
        internal const string RotateOperation = "Rotate";
        internal const string ScaleOperation = "Scale";
        internal const string TransformOperation = "Transform";
        internal const string TangentEdgesOperation = "ShowTangentEdges";
        internal const string CloneOperation = "Clone";
        internal const string SubtractOperation = "Subtract";
        internal const string UniteOperation = "Unite";
        internal const string IntersectOperation = "Intersect";

        internal static bool IsBoolean(string operation) => operation == SubtractOperation || operation == UniteOperation || operation == IntersectOperation;
        internal static bool ValidBooleanCount(string operation, int count) =>
            operation == UniteOperation ? count >= 2 : IsBoolean(operation) && count == 2;

        internal static string InlineActionName(string owner, string operation, int ordinal) => $"{owner}:{operation}:{ordinal}";

        internal static bool IsRotationExpression(string operation, int index) => (operation == RotateOperation || operation == PlacementOperation) && index >= 3;
        internal static bool IsAngle(string operation, int index) => operation == RotateOperation && index == 6;

        // Used together with Auxiliary output; solids share the action names.
        internal static bool IsBasisOperation(string operation) =>
            operation == PlacementOperation || IsBasisTransform(operation) || operation == CloneOperation;

        internal static bool IsBasisTransform(string operation) => operation == ShiftOperation || operation == RotateOperation;
        internal static bool IsSolidOnlyTransform(string operation) => operation == ScaleOperation || operation == TransformOperation || operation == TangentEdgesOperation;
        internal static bool IsTransform(string operation) => IsBasisTransform(operation) || IsSolidOnlyTransform(operation);
        internal static bool HasEditableArguments(string operation) => HasEditablePlacement(operation) || (IsTransform(operation) && operation != TangentEdgesOperation) || operation == PlacementOperation;
        internal static int TransformCount(string operation) => operation == RotateOperation ? 7 : operation == ScaleOperation ? 6 : operation == ShiftOperation ? 3 : operation == TangentEdgesOperation ? 1 : 0;

        // A Lua boolean is stored as a numeric argument internally. Keep the
        // accepted values and literal serialization shared by both edit paths.
        internal static bool IsTangentVisibilityValue(double value) => value == 0 || value == 1;
        internal static string TangentVisibilityLiteral(double value) => value == 1 ? "true" : "false";

        internal static bool UsesCenterPoint(string operation) => operation == SphereOperation;
        internal static bool IsCylinder(string operation) => operation == CylinderOperation || operation == EllipticalCylinderOperation;
        internal static bool SameConstructionKind(string first, string second) =>
            first == second || IsCylinder(first) && IsCylinder(second);

        // A circle supplies both semi-axes; collapsing to a circle retains only X.
        internal static T[] CylinderArgumentsForBase<T>(IReadOnlyList<T> arguments, string operation) =>
            operation == EllipticalCylinderOperation ? new[] { arguments[0] }.Concat(arguments).ToArray()
                : new[] { arguments[0] }.Concat(arguments.Skip(2)).ToArray();

        internal static bool HasCircularBase(string operation) => operation == CylinderOperation || operation == ConeOperation;
        // Fixed-size bases use full extents for rectangular profiles and radii for round ones.
        internal static (double X, double Y) BaseHalfExtents(string operation, double[] values)
        {
            bool circular = HasCircularBase(operation);
            bool elliptical = operation == EllipticalCylinderOperation;
            return (circular || elliptical ? values[0] : values[0] / 2,
                circular ? values[0] : elliptical ? values[1] : values[1] / 2);
        }

        internal static bool SupportsNamedPlacement(string operation) => HasEditablePlacement(operation) && !UsesCenterPoint(operation);
        internal static bool HasEditablePlacement(string operation) => operation == PrismOperation || Dimensions(operation).Count > 0;

        // Prism draft/evaluation values: height, ordered XY pairs, origin XYZ.
        internal static int DimensionCount(string operation, int totalValues) =>
            operation == PrismOperation ? totalValues - 3 : Dimensions(operation).Count;

        internal static bool IsPrismDimensionCount(int count) =>
            count >= 7 && count <= 1 + 2 * MaxPrismVertices && count % 2 == 1;

        internal static bool IsPositiveDimension(string operation, int index, int dimensions) =>
            operation == PrismOperation ? index == 0 : index < dimensions;

        private static readonly string[] Block = { "xSize", "ySize", "zSize" };
        private static readonly string[] Pyramid = { "width", "depth", "height" };
        private static readonly string[] Sphere = { "radius" };
        private static readonly string[] RadiusHeight = { "radius", "height" };
        private static readonly string[] EllipticalCylinder = { "radiusX", "radiusY", "height" };
        internal static readonly IReadOnlyList<string> ShiftArguments = new[] { "dx", "dy", "dz" };
        internal static readonly IReadOnlyList<string> ScaleArguments = new[] { "fixedPoint.x", "fixedPoint.y", "fixedPoint.z", "xScale", "yScale", "zScale" };
        internal static readonly IReadOnlyList<string> PlacementPoint = new[] { "point.x", "point.y", "point.z" };

        internal static IReadOnlyList<string> Dimensions(string operation, int prismDimensions = 7)
        {
            switch (operation)
            {
                case BlockOperation: return Block;
                case PyramidOperation: return Pyramid;
                case PrismOperation:
                    return new[] { "height" }.Concat(Enumerable.Range(1, (prismDimensions - 1) / 2)
                        .SelectMany(i => new[] { $"point{i}.x", $"point{i}.y" })).ToArray();
                case SphereOperation: return Sphere;
                case CylinderOperation:
                case ConeOperation: return RadiusHeight;
                case EllipticalCylinderOperation: return EllipticalCylinder;
                default: return Array.Empty<string>();
            }
        }
    }
}
