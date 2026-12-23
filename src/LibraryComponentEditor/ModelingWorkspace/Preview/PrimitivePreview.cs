using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed partial class PrimitivePreview
    {
        internal PrimitivePreview(MeshGeometry3D mesh, Point3DCollection edges, MeshGeometry3D topology = null)
        {
            Mesh = mesh;
            Topology = topology ?? mesh;
            edges.Freeze();
            Edges = edges;
        }

        // A valid empty volume is not a failure (null). Freeze so it is safe across WPF dispatchers.
        internal static PrimitivePreview Empty { get; } = CreateEmpty();
        internal bool IsEmpty => Mesh.Positions.Count == 0;
        private static PrimitivePreview CreateEmpty()
        {
            var mesh = new MeshGeometry3D();
            mesh.Freeze();
            return new PrimitivePreview(mesh, new Point3DCollection());
        }

        internal MeshGeometry3D Mesh { get; }
        // Keep kernel topology intact across chained Booleans; render-only normal splits must not require welding again.
        internal MeshGeometry3D Topology { get; }
        internal Point3DCollection Edges { get; }

        internal static PrimitivePreview FromRecipe(SolidRecipe shape, string extraOperation = null, double[] extraValues = null)
        {
            return Evaluate(shape, new Dictionary<SolidRecipe, PrimitivePreview>(), extraOperation, extraValues);
        }

        private static PrimitivePreview Evaluate(SolidRecipe shape, Dictionary<SolidRecipe, PrimitivePreview> cache,
            string extraOperation = null, double[] extraValues = null)
        {
            if (shape == null)
                return null;
            if (extraOperation == null && cache.TryGetValue(shape, out var cached))
                return cached;
            var preview = LuaPrimitiveSignatures.IsBoolean(shape.Operation)
                ? BooleanPreview.Calculate(shape.Operation, shape.Operands.Select(operand => Evaluate(operand, cache)).ToArray()).Preview
                : Build(shape.Operation, shape.Values);
            preview = TransformPreview(preview, shape, extraOperation, extraValues);
            if (extraOperation == null)
                cache[shape] = preview;
            return preview;
        }

        private static PrimitivePreview TransformPreview(PrimitivePreview preview, SolidRecipe shape,
            string extraOperation, double[] extraValues)
        {
            if (preview == null || preview.IsEmpty || shape.Steps.Count == 0 && extraOperation == null)
                return preview;

            if (!TryRecipeMatrix(shape, out var matrix, extraOperation, extraValues))
                return null;

            var mesh = preview.Mesh.Clone();
            mesh.Positions = new Point3DCollection(preview.Mesh.Positions.Select(point => matrix.Transform(point)));
            if (mesh.Positions.Any(point => !NumericValue.IsFinite(point.X) || !NumericValue.IsFinite(point.Y) || !NumericValue.IsFinite(point.Z)))
                return null;
            mesh.Normals = new Vector3DCollection(preview.Mesh.Normals.Select(normal => matrix.Transform(normal)));
            mesh.Freeze();
            var topology = mesh;
            if (!ReferenceEquals(preview.Topology, preview.Mesh))
            {
                topology = new MeshGeometry3D
                {
                    Positions = new Point3DCollection(preview.Topology.Positions.Select(point => matrix.Transform(point))),
                    TriangleIndices = preview.Topology.TriangleIndices
                };
                if (topology.Positions.Any(point => !NumericValue.IsFinite(point.X) || !NumericValue.IsFinite(point.Y) || !NumericValue.IsFinite(point.Z)))
                    return null;
                topology.Freeze();
            }
            return new PrimitivePreview(mesh, new Point3DCollection(preview.Edges.Select(point => matrix.Transform(point))), topology);
        }

        private static bool TryRecipeMatrix(SolidRecipe shape, out Matrix3D matrix, string extraOperation = null,
            double[] extraValues = null)
        {
            matrix = Matrix3D.Identity;
            foreach (var step in shape.Steps)
                if (!AppendTransform(ref matrix, step.Operation, step.Values))
                    return false;
            return extraOperation == null || AppendTransform(ref matrix, extraOperation, extraValues);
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
            double angle = values[6] % 360;
            if (TryExactAxialRotation(direction, angle, axis, out var exact))
                matrix.Append(exact);
            else
                matrix.RotateAt(new Quaternion(direction, angle), axis);
            return true;
        }

        // Quarter turns about a coordinate axis have an exactly representable signed-permutation matrix.
        // Quaternion round-off (e.g. cos(90°) ≈ 2e−16) breaks coincident Boolean faces and leaves thin caps.
        private static bool TryExactAxialRotation(Vector3D direction, double angle, Point3D axis, out Matrix3D rotation)
        {
            rotation = Matrix3D.Identity;
            double turns = Math.Round(angle / 90);
            if (angle != turns * 90 || Math.Abs(direction.X) + Math.Abs(direction.Y) + Math.Abs(direction.Z) != 1)
                return false;
            int quarter = ((int)turns % 4 + 4) % 4;
            double cos = quarter == 0 ? 1 : quarter == 2 ? -1 : 0;
            double sin = quarter == 1 ? 1 : quarter == 3 ? -1 : 0;
            if (direction.X != 0 && direction.Y == 0 && direction.Z == 0)
            {
                sin *= direction.X;
                rotation.M22 = cos; rotation.M23 = sin; rotation.M32 = -sin; rotation.M33 = cos;
            }
            else if (direction.Y != 0 && direction.X == 0 && direction.Z == 0)
            {
                sin *= direction.Y;
                rotation.M11 = cos; rotation.M13 = -sin; rotation.M31 = sin; rotation.M33 = cos;
            }
            else if (direction.Z != 0 && direction.X == 0 && direction.Y == 0)
            {
                sin *= direction.Z;
                rotation.M11 = cos; rotation.M12 = sin; rotation.M21 = -sin; rotation.M22 = cos;
            }
            else return false;
            var offset = axis - rotation.Transform(axis);
            rotation.Translate(offset);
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
