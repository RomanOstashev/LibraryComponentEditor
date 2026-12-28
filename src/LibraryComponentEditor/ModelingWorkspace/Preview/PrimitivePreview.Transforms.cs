using System;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed partial class PrimitivePreview
    {
        private static PrimitivePreview TransformPreview(PrimitivePreview preview, SolidRecipe shape,
            string extraOperation, double[] extraValues)
        {
            if (preview == null || preview.IsEmpty || shape.Placement == null && shape.Steps.Count == 0 && extraOperation == null)
                return preview;

            if (!TryRecipeMatrix(shape, out var matrix, extraOperation, extraValues))
                return null;

            var mesh = preview.Mesh.Clone();
            mesh.Positions = new Point3DCollection(preview.Mesh.Positions.Select(point => matrix.Transform(point)));
            if (mesh.Positions.Any(point => !NumericValue.IsFinite(point.X) || !NumericValue.IsFinite(point.Y) || !NumericValue.IsFinite(point.Z))
                || shape.Placement != null && !HasVolume(mesh.Positions))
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
            var edges = new Point3DCollection(preview.Edges.Select(point => matrix.Transform(point)));
            var selection = ReferenceEquals(preview.Edges, preview.SelectionEdges) ? edges
                : new Point3DCollection(preview.SelectionEdges.Select(point => matrix.Transform(point)));
            return new PrimitivePreview(mesh, edges, topology, selection);
        }

        // A rotated solid can be flat although all three world bounds are
        // nonzero. Check rank of the actual transformed mesh differences.
        private static bool HasVolume(Point3DCollection points)
        {
            if (points.Count < 4)
                return false;
            var origin = points[0];
            Vector3D Direction(Point3D point)
            {
                Vector3D delta = point - origin;
                double scale = Math.Max(Math.Abs(delta.X), Math.Max(Math.Abs(delta.Y), Math.Abs(delta.Z)));
                return scale > 0 && NumericValue.IsFinite(scale) ? delta / scale : new Vector3D();
            }
            var directions = points.Select(Direction).ToArray();
            var first = directions.FirstOrDefault(v => v.LengthSquared > 0);
            if (first.LengthSquared == 0)
                return false;
            var normal = new Vector3D();
            double largest = 0;
            foreach (var direction in directions)
            {
                var cross = Vector3D.CrossProduct(first, direction);
                double scale = Math.Max(Math.Abs(cross.X), Math.Max(Math.Abs(cross.Y), Math.Abs(cross.Z)));
                if (scale > largest)
                {
                    largest = scale;
                    normal = cross / scale;
                }
            }
            return largest > 0 && directions.Any(v => Vector3D.DotProduct(normal, v) != 0);
        }

        private static bool TryRecipeMatrix(SolidRecipe shape, out Matrix3D matrix, string extraOperation = null,
            double[] extraValues = null)
        {
            matrix = Matrix3D.Identity;
            if (shape.Placement != null)
            {
                if (!PlacementBasis.TryAxes(shape.Placement, out var x, out var y, out var z))
                    return false;
                var origin = shape.Placement;
                matrix = new Matrix3D(x[0], x[1], x[2], 0, y[0], y[1], y[2], 0,
                    z[0], z[1], z[2], 0, origin[0], origin[1], origin[2], 1);
            }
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
    }
}
