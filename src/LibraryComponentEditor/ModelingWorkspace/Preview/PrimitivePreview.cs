using System;
using System.Linq;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed class PrimitivePreview
    {
        private PrimitivePreview(MeshGeometry3D mesh, Point3DCollection edges)
        {
            Mesh = mesh;
            edges.Freeze();
            Edges = edges;
        }

        internal MeshGeometry3D Mesh { get; }
        internal Point3DCollection Edges { get; }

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
            if (mesh.Positions.Any(point => !NumericValue.IsFinite(point.X) || !NumericValue.IsFinite(point.Y) || !NumericValue.IsFinite(point.Z)))
                return null;
            mesh.Normals = new Vector3DCollection(preview.Mesh.Normals.Select(normal => matrix.Transform(normal)));
            mesh.Freeze();
            return new PrimitivePreview(mesh, new Point3DCollection(preview.Edges.Select(point => matrix.Transform(point))));
        }

        internal static int FaceAt(SolidRecipe shape, Point3D point)
        {
            if (shape == null)
                return 0;
            var matrix = Matrix3D.Identity;
            foreach (var step in shape.Steps)
                if (!AppendTransform(ref matrix, step.Operation, step.Values))
                    return 0;
            if (!matrix.HasInverse)
                return 0;
            matrix.Invert();
            var hit = matrix.Transform(point);
            var v = shape.Values;
            bool cylinder = shape.Operation == LuaPrimitiveSignatures.CylinderOperation;
            int n = cylinder ? 2 : 3;
            double epsilon = Math.Max(1e-6, v.Take(n).Min() * 1e-6);
            bool Near(double a, double b) => Math.Abs(a - b) <= epsilon;
            var faces = new System.Collections.Generic.List<int>();
            if (Near(hit.Z, v[n + 2])) faces.Add(-3);
            if (Near(hit.Z, v[n + 2] + v[n - 1])) faces.Add(3);
            if (cylinder)
            {
                double x = hit.X - v[n], y = hit.Y - v[n + 1];
                if (Math.Sqrt(x * x + y * y) >= v[0] - epsilon)
                    return 0;
            }
            else
            {
                if (Near(hit.X, v[n] - v[0] / 2)) faces.Add(-1);
                if (Near(hit.X, v[n] + v[0] / 2)) faces.Add(1);
                if (Near(hit.Y, v[n + 1] - v[1] / 2)) faces.Add(-2);
                if (Near(hit.Y, v[n + 1] + v[1] / 2)) faces.Add(2);
            }
            return faces.Count == 1 ? faces[0] : 0;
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
            if (scale == 0 || !NumericValue.IsFinite(scale) || !NumericValue.IsFinite(values[6]))
                return false;
            direction /= scale;
            var axis = new Point3D(values[0], values[1], values[2]);
            matrix.RotateAt(new Quaternion(direction, values[6] % 360), axis);
            return true;
        }

        internal static PrimitivePreview Build(string operation, double[] values)
        {
            int dimensions = LuaPrimitiveSignatures.Dimensions(operation).Count;
            if (!LuaPrimitiveSignatures.HasEditablePlacement(operation) || values.Length != dimensions + 3
                || !values.All(NumericValue.IsFinite)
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
