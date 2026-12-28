using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed partial class PrimitivePreview
    {
        private static PrimitivePreview BuildPrism(PrismPolygon polygon, double[] values)
        {
            int n = polygon.Points.Length, originIndex = values.Length - 3;
            var origin = new Point3D(values[originIndex], values[originIndex + 1], values[originIndex + 2]);
            double height = values[0];
            var bottom = polygon.Points.Select(p => origin + new Vector3D(p.X, p.Y, 0)).ToArray();
            var top = bottom.Select(p => p + new Vector3D(0, 0, height)).ToArray();
            var topology = new MeshGeometry3D { Positions = new Point3DCollection(bottom.Concat(top)), TriangleIndices = new Int32Collection() };
            var mesh = new MeshGeometry3D
            {
                Positions = topology.Positions.Clone(),
                TriangleIndices = new Int32Collection(),
                Normals = new Vector3DCollection(Enumerable.Repeat(new Vector3D(0, 0, -1), n)
                    .Concat(Enumerable.Repeat(new Vector3D(0, 0, 1), n)))
            };
            for (int i = 0; i < polygon.Triangles.Length; i += 3)
            {
                int a = polygon.Triangles[i], b = polygon.Triangles[i + 1], c = polygon.Triangles[i + 2];
                Triangle(topology.TriangleIndices, a, c, b);
                Triangle(topology.TriangleIndices, a + n, b + n, c + n);
            }
            mesh.TriangleIndices = topology.TriangleIndices.Clone();
            var edges = new Point3DCollection();
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                Triangle(topology.TriangleIndices, i, next, next + n);
                Triangle(topology.TriangleIndices, i, next + n, i + n);
                int start = mesh.Positions.Count;
                var normal = PrismSideNormal(polygon, i);
                foreach (var p in new[] { bottom[i], bottom[next], top[next], top[i] })
                {
                    mesh.Positions.Add(p);
                    mesh.Normals.Add(normal);
                }
                Triangle(mesh.TriangleIndices, start, start + 1, start + 2);
                Triangle(mesh.TriangleIndices, start, start + 2, start + 3);
                edges.Add(bottom[i]); edges.Add(bottom[next]);
                edges.Add(top[i]); edges.Add(top[next]);
                edges.Add(bottom[i]); edges.Add(top[i]);
            }
            topology.Freeze();
            mesh.Freeze();
            // Bottom/top triangles alternate; each extruded polygon edge is one planar side.
            int capTriangles = polygon.Triangles.Length / 3 * 2;
            var surfaces = Enumerable.Range(0, topology.TriangleIndices.Count / 3).Select(i =>
                i < capTriangles ? (i % 2) * 2 : 4 + ((i - capTriangles) / 2) * 2).ToArray();
            return new PrimitivePreview(mesh, edges, topology, surfaceIds: surfaces);

            void Triangle(Int32Collection indices, int a, int b, int c)
            {
                indices.Add(a); indices.Add(b); indices.Add(c);
            }
        }

        private static Vector3D PrismSideNormal(PrismPolygon polygon, int index)
        {
            var a = polygon.Points[index]; var b = polygon.Points[(index + 1) % polygon.Points.Length];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double scale = Math.Max(Math.Abs(dx), Math.Abs(dy));
            var normal = new Vector3D(dy / scale, -dx / scale, 0);
            normal.Normalize();
            return normal;
        }

        private static (Point3D Origin, Vector3D Normal)? PrismPortSurface(double[] values, Point3D hit, bool snap)
        {
            if (!PrismPolygon.TryCreate(values, out var polygon, out _))
                return null;
            int index = values.Length - 3;
            var origin = new Point3D(values[index], values[index + 1], values[index + 2]);
            var delta = hit - origin;
            double height = values[0], epsilon = Math.Min(1e-6 * Math.Max(1, height), height * 0.001);
            if (delta.Z < -epsilon || delta.Z > height + epsilon)
                return null;
            if (Math.Abs(delta.Z) <= epsilon || Math.Abs(delta.Z - height) <= epsilon)
            {
                if (!polygon.Contains(delta.X, delta.Y))
                    return null;
                var center = polygon.Centroid();
                bool top = Math.Abs(delta.Z - height) <= epsilon;
                var normal = new Vector3D(0, 0, top ? 1 : -1);
                // A concave polygon's centroid may be outside the face.
                return (snap && polygon.Contains(center.X, center.Y)
                    ? origin + new Vector3D(center.X, center.Y, top ? height : 0) : hit, normal);
            }
            for (int i = 0; i < polygon.Points.Length; i++)
            {
                var a = polygon.Points[i]; var b = polygon.Points[(i + 1) % polygon.Points.Length];
                double dx = b.X - a.X, dy = b.Y - a.Y;
                double lengthScale = Math.Max(Math.Abs(dx), Math.Abs(dy));
                var normal = PrismSideNormal(polygon, i);
                double tolerance = Math.Min(epsilon, lengthScale * 0.001);
                if (Math.Abs((delta.X - a.X) * normal.X + (delta.Y - a.Y) * normal.Y) <= tolerance
                    && delta.X >= Math.Min(a.X, b.X) - tolerance && delta.X <= Math.Max(a.X, b.X) + tolerance
                    && delta.Y >= Math.Min(a.Y, b.Y) - tolerance && delta.Y <= Math.Max(a.Y, b.Y) + tolerance)
                    return (snap ? origin + new Vector3D(a.X + dx / 2, a.Y + dy / 2, height / 2) : hit, normal);
            }
            return null;
        }
    }
}
