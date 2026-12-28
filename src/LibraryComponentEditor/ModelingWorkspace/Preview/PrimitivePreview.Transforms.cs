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

            bool scaled = shape.Steps.Any(step => step.Operation == LuaPrimitiveSignatures.ScaleOperation) || extraOperation == LuaPrimitiveSignatures.ScaleOperation;
            Matrix3D inverse = Matrix3D.Identity;
            if (scaled && !TryInvertLinear(matrix, out inverse))
                return null;
            var mesh = preview.Mesh.Clone();
            mesh.Positions = new Point3DCollection(preview.Mesh.Positions.Select(point => matrix.Transform(point)));
            if (mesh.Positions.Any(point => !NumericValue.IsFinite(point.X) || !NumericValue.IsFinite(point.Y) || !NumericValue.IsFinite(point.Z))
                || (shape.Placement != null || scaled || shape.Steps.Any(step => step.Operation == LuaPrimitiveSignatures.TransformOperation)
                    || extraOperation == LuaPrimitiveSignatures.TransformOperation) && !HasVolume(mesh.Positions))
                return null;
            if (scaled)
            {
                var normals = new Vector3DCollection(preview.Mesh.Normals.Select(normal => TransformNormal(normal, inverse)));
                if (normals.Any(normal => normal.LengthSquared == 0))
                    return null;
                mesh.Normals = normals;
            }
            else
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
            if (scaled && (edges.Concat(selection).Any(point => !NumericValue.IsFinite(point.X) || !NumericValue.IsFinite(point.Y) || !NumericValue.IsFinite(point.Z))
                || !NumericValue.IsFinite(mesh.Bounds.SizeX) || !NumericValue.IsFinite(mesh.Bounds.SizeY) || !NumericValue.IsFinite(mesh.Bounds.SizeZ)))
                return null;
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

    }
}
