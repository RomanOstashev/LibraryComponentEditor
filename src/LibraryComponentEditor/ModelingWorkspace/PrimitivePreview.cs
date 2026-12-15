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
            StyleParameterOption[] boundParameters = null, string[] formulas = null)
        {
            bool cylinder = operation == LuaPrimitiveSignatures.CylinderOperation;
            var dimensionFields = cylinder ? CylinderFields : BlockFields;
            var defaults = cylinder ? new[] { 100d, 100, 0, 0, 0 } : new[] { 100d, 100, 100, 0, 0, 0 };
            var values = initial ?? defaults;
            var fields = dimensionFields.Concat(OriginFields).Select((name, i) =>
                new DraftField(name, values[i], defaults[i], i < dimensionFields.Length,
                    readOnly?[i] == true, bindable?[i] != false, boundParameters?[i], formulas?[i])).ToArray();
            return new ConstructionDraft(sourceText, operation, targetId, fields);
        }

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
