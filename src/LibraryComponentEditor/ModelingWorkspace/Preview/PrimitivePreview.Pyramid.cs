using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed partial class PrimitivePreview
    {
        private static Point3D[] PyramidCorners(Point3D origin, double halfX, double halfY) => new[]
        {
            origin + new Vector3D(-halfX, -halfY, 0),
            origin + new Vector3D(halfX, -halfY, 0),
            origin + new Vector3D(halfX, halfY, 0),
            origin + new Vector3D(-halfX, halfY, 0)
        };

        private static PrimitivePreview BuildPyramid(Point3D origin, double halfX, double halfY, double height)
        {
            var corners = PyramidCorners(origin, halfX, halfY);
            var apex = origin + new Vector3D(0, 0, height);
            // Five shared vertices, six outward-wound triangles. Split render
            // vertices by face to preserve sharp edges without changing topology.
            var topology = new MeshGeometry3D
            {
                Positions = new Point3DCollection(corners),
                TriangleIndices = new Int32Collection { 0, 2, 1, 0, 3, 2 }
            };
            topology.Positions.Add(apex);
            var mesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection(corners),
                Normals = new Vector3DCollection(),
                TriangleIndices = topology.TriangleIndices.Clone()
            };
            var edges = new Point3DCollection();
            for (int i = 0; i < 4; i++)
                mesh.Normals.Add(new Vector3D(0, 0, -1));
            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) % 4;
                topology.TriangleIndices.Add(i);
                topology.TriangleIndices.Add(next);
                topology.TriangleIndices.Add(4);
                var side = PyramidSide(i, halfX, halfY);
                var normal = PyramidSideNormal(side.Direction, side.HalfSpan, height);
                int start = mesh.Positions.Count;
                foreach (var point in new[] { corners[i], corners[next], apex })
                {
                    mesh.Positions.Add(point);
                    mesh.Normals.Add(normal);
                    mesh.TriangleIndices.Add(start++);
                }
                edges.Add(corners[i]);
                edges.Add(corners[next]);
                edges.Add(corners[i]);
                edges.Add(apex);
            }
            topology.Freeze();
            mesh.Freeze();
            return new PrimitivePreview(mesh, edges, topology, surfaceIds: new[] { 0, 0, 2, 4, 6, 8 });
        }

        private static Vector3D PyramidSideNormal(Vector3D radial, double half, double height)
        {
            double scale = Math.Max(half, height);
            var normal = radial * (height / scale) + new Vector3D(0, 0, half / scale);
            normal.Normalize();
            return normal;
        }

        // One face definition for both rendering and hit classification.
        // Ordering matches the counterclockwise base corners.
        private static (Vector3D Direction, double HalfSpan) PyramidSide(int face, double halfX, double halfY)
        {
            switch (face)
            {
                case 0: return (new Vector3D(0, -1, 0), halfY);
                case 1: return (new Vector3D(1, 0, 0), halfX);
                case 2: return (new Vector3D(0, 1, 0), halfY);
                default: return (new Vector3D(-1, 0, 0), halfX);
            }
        }

        private static (Point3D Origin, Vector3D Normal)? PyramidPortSurface(
            Point3D origin, double halfX, double halfY, double height, Point3D hit, double epsilon, bool snap)
        {
            epsilon = Math.Min(epsilon, Math.Min(Math.Min(halfX, halfY), height) * 0.001);
            var delta = hit - origin;
            if (delta.Z < -epsilon || delta.Z >= height - epsilon ||
                Math.Abs(delta.X) > halfX + epsilon || Math.Abs(delta.Y) > halfY + epsilon)
                return null;
            if (Math.Abs(delta.Z) <= epsilon)
                return (snap ? origin : hit, new Vector3D(0, 0, -1));

            // Find the actual triangular plane, not a face of its bounding box.
            double remaining = 1 - delta.Z / height;
            if (Math.Abs(delta.X) > halfX * remaining + epsilon ||
                Math.Abs(delta.Y) > halfY * remaining + epsilon)
                return null;
            for (int face = 0; face < 4; face++)
            {
                var (radial, half) = PyramidSide(face, halfX, halfY);
                if (Math.Abs(Vector3D.DotProduct(delta, radial) - half * remaining) > epsilon)
                    continue;
                // Triangle centroid: two base corners and the apex.
                var center = origin + radial * (half * (2d / 3)) + new Vector3D(0, 0, height / 3);
                return (snap ? center : hit, PyramidSideNormal(radial, half, height));
            }
            return null;
        }
    }
}
