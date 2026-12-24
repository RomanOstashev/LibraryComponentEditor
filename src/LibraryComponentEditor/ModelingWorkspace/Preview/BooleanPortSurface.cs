using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.ModelingWorkspace
{
    // The Boolean result is a displayed, faceted surface, not an analytic primitive.
    // Use the very triangle picked in the current rendered mesh; do not evaluate the recipe again.
    internal static class BooleanPortSurface
    {
        private static readonly ConditionalWeakTable<MeshGeometry3D, SurfacePatches> Patches =
            new ConditionalWeakTable<MeshGeometry3D, SurfacePatches>();

        internal static (Point3D Origin, Vector3D Normal)? At(RayMeshGeometry3DHitTestResult hit, bool snap)
        {
            var mesh = hit.MeshHit;
            int a = hit.VertexIndex1, b = hit.VertexIndex2, c = hit.VertexIndex3;
            var triangle = new Triangle(mesh.Positions[a], mesh.Positions[b], mesh.Positions[c]);
            if (triangle.Area == 0)
                return null;
            var origin = hit.PointHit;
            if (snap)
                origin = Patches.GetValue(mesh, geometry => new SurfacePatches(geometry))
                    .CenterAt(Key(a, b, c)) ?? origin;
            return (origin, triangle.Normal);
        }

        private static (int, int, int) Key(int a, int b, int c)
        {
            if (a > b) (a, b) = (b, a);
            if (b > c) (b, c) = (c, b);
            if (a > b) (a, b) = (b, a);
            return (a, b, c);
        }

        private sealed class SurfacePatches
        {
            private const double CoplanarTolerance = 1e-8;
            private static readonly double SmoothLimit = Math.Cos(Math.PI / 18);
            private readonly Dictionary<(int, int, int), int> _index = new Dictionary<(int, int, int), int>();
            private readonly Dictionary<(Point3D, Point3D), List<int>> _edges = new Dictionary<(Point3D, Point3D), List<int>>();
            private readonly List<Triangle> _triangles = new List<Triangle>();
            private readonly Dictionary<int, Point3D?> _centers = new Dictionary<int, Point3D?>();

            internal SurfacePatches(MeshGeometry3D mesh)
            {
                for (int i = 0; i < mesh.TriangleIndices.Count; i += 3)
                {
                    int a = mesh.TriangleIndices[i], b = mesh.TriangleIndices[i + 1], c = mesh.TriangleIndices[i + 2];
                    var triangle = new Triangle(mesh.Positions[a], mesh.Positions[b], mesh.Positions[c]);
                    if (triangle.Area == 0)
                        continue;
                    int index = _triangles.Count;
                    _index[Key(a, b, c)] = index;
                    _triangles.Add(triangle);
                    foreach (var edge in triangle.Edges)
                    {
                        if (!_edges.TryGetValue(edge, out var incident))
                            _edges[edge] = incident = new List<int>();
                        incident.Add(index);
                    }
                }
            }

            internal Point3D? CenterAt((int, int, int) key)
            {
                if (!_index.TryGetValue(key, out int start))
                    return null;
                if (_centers.TryGetValue(start, out var cached))
                    return cached;

                var face = new HashSet<int> { start };
                var pending = new Queue<int>();
                pending.Enqueue(start);
                var normal = _triangles[start].Normal;
                var reference = _triangles[start].A;
                var weighted = new Vector3D();
                double totalArea = 0;
                bool smooth = false;
                while (pending.Count != 0)
                {
                    var triangle = _triangles[pending.Dequeue()];
                    weighted += triangle.Area * (triangle.Center - reference);
                    totalArea += triangle.Area;
                    foreach (var edge in triangle.Edges)
                        foreach (int neighbor in _edges[edge])
                        {
                            if (face.Contains(neighbor))
                                continue;
                            double direction = Vector3D.DotProduct(normal, _triangles[neighbor].Normal);
                            if (direction >= 1 - CoplanarTolerance)
                            {
                                face.Add(neighbor);
                                pending.Enqueue(neighbor);
                            }
                            else if (direction > SmoothLimit)
                            {
                                // A small bend marks a curved tessellated surface; it has no planar face center.
                                smooth = true;
                            }
                        }
                }

                Point3D? center = null;
                if (!smooth && totalArea > 0)
                {
                    var candidate = reference + weighted / totalArea;
                    // A ring or concave patch can have its centroid in empty space. Never snap off the material.
                    foreach (int index in face)
                        if (_triangles[index].Contains(candidate))
                        {
                            center = candidate;
                            break;
                        }
                }
                foreach (int index in face)
                    _centers[index] = center;
                return center;
            }
        }

        private readonly struct Triangle
        {
            internal readonly Point3D A, B, C;
            internal readonly Vector3D Normal;
            internal readonly double Area;

            internal Triangle(Point3D a, Point3D b, Point3D c)
            {
                A = a; B = b; C = c;
                var cross = Vector3D.CrossProduct(b - a, c - a);
                double length = cross.Length;
                Area = NumericValue.IsFinite(length) ? length / 2 : 0;
                Normal = Area > 0 ? cross / length : default;
            }

            internal Point3D Center => A + ((B - A) + (C - A)) / 3;
            internal IEnumerable<(Point3D, Point3D)> Edges
            {
                get
                {
                    yield return Edge(A, B);
                    yield return Edge(B, C);
                    yield return Edge(C, A);
                }
            }

            internal bool Contains(Point3D point)
            {
                double tolerance = 2 * Area * 1e-8;
                var normal = Normal;
                return Side(A, B) >= -tolerance && Side(B, C) >= -tolerance && Side(C, A) >= -tolerance;
                double Side(Point3D from, Point3D to) => Vector3D.DotProduct(normal,
                    Vector3D.CrossProduct(to - from, point - from));
            }

            private static (Point3D, Point3D) Edge(Point3D a, Point3D b) =>
                a.X < b.X || a.X == b.X && (a.Y < b.Y || a.Y == b.Y && a.Z <= b.Z) ? (a, b) : (b, a);
        }
    }
}
