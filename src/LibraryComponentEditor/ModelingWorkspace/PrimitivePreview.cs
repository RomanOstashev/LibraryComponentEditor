using System;
using System.Linq;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed class PrimitivePreview
    {
        private static readonly string[] BlockFields = { "Размер X", "Размер Y", "Размер Z" };
        private static readonly string[] CylinderFields = { "Радиус", "Высота" };
        private static readonly string[] ShiftFields = { "Смещение X", "Смещение Y", "Смещение Z" };
        private static readonly string[] RotationFields =
            { "X точки оси", "Y точки оси", "Z точки оси", "X направления", "Y направления", "Z направления", "Угол" };
        private static readonly string[] OriginFields = { "X основания", "Y основания", "Z основания" };

        private PrimitivePreview(MeshGeometry3D mesh, Point3DCollection edges)
        {
            Mesh = mesh;
            edges.Freeze();
            Edges = edges;
        }

        internal MeshGeometry3D Mesh { get; }
        internal Point3DCollection Edges { get; }

        internal static ConstructionDraft CreateDraft(string sourceText, string operation, Guid? targetId = null,
            double[] initial = null, bool[] readOnly = null, bool[] bindable = null,
            StyleParameterOption[] boundParameters = null, string[] formulas = null, Guid? inputId = null)
        {
            if (operation == LuaPrimitiveSignatures.CloneOperation)
                return new ConstructionDraft(sourceText, operation, targetId, inputId);

            bool cylinder = operation == LuaPrimitiveSignatures.CylinderOperation;
            bool rotate = operation == LuaPrimitiveSignatures.RotateOperation;
            bool transform = LuaPrimitiveSignatures.IsTransform(operation);

            var names = rotate ? RotationFields : transform ? ShiftFields
                : (cylinder ? CylinderFields : BlockFields).Concat(OriginFields).ToArray();
            var defaults = rotate ? new[] { 0d, 0, 0, 0, 0, 1, 90 }
                : transform ? new[] { 0d, 0, 0 }
                : cylinder ? new[] { 100d, 100, 0, 0, 0 } : new[] { 100d, 100, 100, 0, 0, 0 };
            var values = initial ?? defaults;
            int positiveCount = LuaPrimitiveSignatures.Dimensions(operation).Count;
            var fields = names.Select((name, i) =>
                new DraftField(name, values[i], defaults[i], i < positiveCount,
                    readOnly?[i] == true, (!rotate || LuaPrimitiveSignatures.IsRotationExpression(operation, i)) && bindable?[i] != false, boundParameters?[i], formulas?[i],
                    rotate && i >= 3 ? (i == 6 ? "°" : "") : "мм")).ToArray();
            return new ConstructionDraft(sourceText, operation, targetId, inputId, fields);
        }

        internal static PrimitivePreview FromRecipe(SolidRecipe shape, string extraOperation = null, double[] extraValues = null)
        {
            if (shape == null)
                return null;
            var preview = Build(shape.Operation, shape.Values);
            if (preview == null || shape.Steps.Count == 0 && extraOperation == null)
                return preview;

            var matrix = Matrix3D.Identity;
            foreach (var step in shape.Steps)
                if (!AppendTransform(ref matrix, step.Operation, step.Values))
                    return null;
            if (extraOperation != null && !AppendTransform(ref matrix, extraOperation, extraValues))
                return null;

            var mesh = preview.Mesh.Clone();
            mesh.Positions = new Point3DCollection(preview.Mesh.Positions.Select(point => matrix.Transform(point)));
            if (mesh.Positions.Any(point => !IsFinite(point.X) || !IsFinite(point.Y) || !IsFinite(point.Z)))
                return null;
            mesh.Normals = new Vector3DCollection(preview.Mesh.Normals.Select(normal => matrix.Transform(normal)));
            mesh.Freeze();
            return new PrimitivePreview(mesh, new Point3DCollection(preview.Edges.Select(point => matrix.Transform(point))));
        }

        private static bool AppendTransform(ref Matrix3D matrix, string operation, double[] values)
        {
            if (operation == LuaPrimitiveSignatures.ShiftOperation)
            {
                matrix.Translate(new Vector3D(values[0], values[1], values[2]));
                return true;
            }

            var direction = new Vector3D(values[3], values[4], values[5]);
            double scale = Math.Max(Math.Abs(direction.X), Math.Max(Math.Abs(direction.Y), Math.Abs(direction.Z)));
            if (scale == 0 || !IsFinite(scale) || !IsFinite(values[6]))
                return false;
            direction /= scale;
            var axis = new Point3D(values[0], values[1], values[2]);
            matrix.RotateAt(new Quaternion(direction, values[6] % 360), axis);
            return true;
        }

        private static bool IsFinite(double value) => !double.IsInfinity(value) && !double.IsNaN(value);

        internal static PrimitivePreview Build(string operation, double[] values)
        {
            int dimensions = LuaPrimitiveSignatures.Dimensions(operation).Count;
            if (!LuaPrimitiveSignatures.HasEditablePlacement(operation) || values.Length != dimensions + 3
                || values.Any(value => double.IsNaN(value) || double.IsInfinity(value))
                || values.Take(dimensions).Any(value => value <= 0))
                return null;

            bool cylinder = operation == LuaPrimitiveSignatures.CylinderOperation;
            double halfX = cylinder ? values[0] : values[0] / 2;
            double halfY = cylinder ? values[0] : values[1] / 2;
            double height = values[dimensions - 1];
            var origin = new Point3D(values[dimensions], values[dimensions + 1], values[dimensions + 2]);
            double minX = origin.X - halfX, maxX = origin.X + halfX;
            double minY = origin.Y - halfY, maxY = origin.Y + halfY;
            double maxZ = origin.Z + height;
            if (minX >= maxX || minY >= maxY || origin.Z >= maxZ
                || double.IsInfinity(maxX - minX) || double.IsInfinity(maxY - minY) || double.IsInfinity(maxZ))
                return null;

            var mesh = new MeshBuilder(true, false);
            var edges = new Point3DCollection();
            if (cylinder)
            {
                const int segments = 64;
                mesh.AddCylinder(origin, new Point3D(origin.X, origin.Y, maxZ), halfX, segments, true, true);
                AddRim(edges, origin, halfX, segments);
                AddRim(edges, new Point3D(origin.X, origin.Y, maxZ), halfX, segments);
            }
            else
            {
                mesh.AddBox(new Point3D(origin.X, origin.Y, origin.Z + height / 2), values[0], values[1], height);
            }

            var geometry = mesh.ToMesh(freeze: true);
            if (!cylinder)
                AddBoxEdges(edges, geometry.Bounds);
            return new PrimitivePreview(geometry, edges);
        }

        private static void AddRim(Point3DCollection edges, Point3D center, double radius, int segments)
        {
            var first = center + new Vector3D(radius, 0, 0);
            var previous = first;
            for (int i = 1; i < segments; i++)
            {
                double angle = i * (2 * Math.PI / segments);
                var next = center + new Vector3D(Math.Cos(angle) * radius, Math.Sin(angle) * radius, 0);
                edges.Add(previous);
                edges.Add(next);
                previous = next;
            }
            edges.Add(previous);
            edges.Add(first);
        }

        private static void AddBoxEdges(Point3DCollection edges, Rect3D bounds)
        {
            var corners = new Point3D[8];
            for (int i = 0; i < corners.Length; i++)
                corners[i] = new Point3D(bounds.X + ((i & 1) != 0 ? bounds.SizeX : 0),
                    bounds.Y + ((i & 2) != 0 ? bounds.SizeY : 0),
                    bounds.Z + ((i & 4) != 0 ? bounds.SizeZ : 0));

            for (int axis = 1; axis <= 4; axis <<= 1)
                for (int i = 0; i < corners.Length; i++)
                    if ((i & axis) == 0)
                    {
                        edges.Add(corners[i]);
                        edges.Add(corners[i | axis]);
                    }
        }
    }
}
