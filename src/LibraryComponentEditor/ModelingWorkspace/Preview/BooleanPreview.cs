using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal static class BooleanPreview
    {
        internal static (PrimitivePreview Preview, string Error) Calculate(string operation, IReadOnlyList<PrimitivePreview> operands)
        {
            if (!LuaPrimitiveSignatures.ValidBooleanCount(operation, operands.Count) || operands.Any(mesh => mesh == null))
                return (null, "Не удалось построить один из операндов.");
            try
            {
                string directory = Path.GetDirectoryName(typeof(BooleanPreview).Assembly.Location);
                using (var native = new NativeBoolean(Path.Combine(directory, "LceBooleanNative.dll")))
                {
                    var current = operands[0];
                    for (int i = 1; i < operands.Count; i++)
                    {
                        var next = operands[i];
                        if (current.IsEmpty || next.IsEmpty)
                        {
                            current = operation == LuaPrimitiveSignatures.IntersectOperation ? PrimitivePreview.Empty
                                : operation == LuaPrimitiveSignatures.UniteOperation && current.IsEmpty ? next : current;
                            continue;
                        }
                        var result = native.Calculate(new NativeBooleanMesh(current.Topology, surfaceIds: current.SurfaceIds),
                            new NativeBooleanMesh(next.Topology, surfaceIds: next.SurfaceIds),
                            NativeOperation(operation), repair: true);
                        if (result.Info.Status == 1)
                            current = PrimitivePreview.Empty;
                        else if (result.Info.Status != 0)
                            return (null, "Не удалось вычислить булеву операцию: проверьте геометрию операндов.");
                        else
                            current = FromMesh(result, current, next);
                    }
                    // Even if an empty operand leaves the other mesh intact, this is a
                    // new result. Only existing seam visibility is inherited, not
                    // a blanket flag that would hide newly created seams.
                    return (current.TangentSeams.Count == 0 ? current.WithTangentVisibility(true) : current, current.IsEmpty ? "Булева операция не оставила объёма." : null);
                }
            }
            catch (Exception exception) when (exception is Win32Exception || exception is InvalidOperationException ||
                exception is ArgumentException || exception is OverflowException || exception is IOException)
            {
                return (null, "Не удалось вычислить булеву операцию. " + exception.Message);
            }
        }

        // ABI shared with D01: 0 subtraction, 1 union, 2 intersection.
        private static int NativeOperation(string operation) =>
            operation == LuaPrimitiveSignatures.SubtractOperation ? 0
            : operation == LuaPrimitiveSignatures.UniteOperation ? 1
            : operation == LuaPrimitiveSignatures.IntersectOperation ? 2
            : throw new ArgumentException("Неподдерживаемая булева операция.", nameof(operation));

        private static PrimitivePreview FromMesh(NativeBooleanResult result, PrimitivePreview left, PrimitivePreview right)
        {
            var points = Enumerable.Range(0, result.Info.Vertices).Select(index =>
                new Point3D(result.Points[index * 3], result.Points[index * 3 + 1], result.Points[index * 3 + 2])).ToArray();
            if (points.Any(point => !NumericValue.IsFinite(point.X) || !NumericValue.IsFinite(point.Y) || !NumericValue.IsFinite(point.Z)))
                throw new InvalidOperationException("Некорректные координаты сетки.");
            var mesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection(),
                Normals = new Vector3DCollection(),
                TriangleIndices = new Int32Collection()
            };
            if (result.SurfaceIds.Length != result.Indices.Length / 3 || result.SurfaceIds.Any(id => id < 0))
                throw new InvalidOperationException("Некорректные идентификаторы граней.");
            var adjacent = new Dictionary<(int A, int B), (Vector3D Normal, int Surface)>();
            var edges = new Point3DCollection();
            var tangentEdges = new Dictionary<(int A, int B, bool Visible), Point3DCollection>();
            var inheritedSeams = new[] { left.TangentSeams.ToLookup(seam => seam.Surfaces),
                right.TangentSeams.ToLookup(seam => seam.Surfaces) };
            for (int i = 0; i < result.Indices.Length; i += 3)
            {
                int a = result.Indices[i], b = result.Indices[i + 1], c = result.Indices[i + 2];
                if (a < 0 || b < 0 || c < 0 || a >= points.Length || b >= points.Length || c >= points.Length)
                    throw new InvalidOperationException("Некорректные индексы сетки.");
                var normal = Vector3D.CrossProduct(points[b] - points[a], points[c] - points[a]);
                double length = normal.Length;
                if (!NumericValue.IsFinite(length) || length == 0)
                    continue;
                normal /= length;
                foreach (int index in new[] { a, b, c })
                {
                    mesh.TriangleIndices.Add(mesh.Positions.Count);
                    mesh.Positions.Add(points[index]);
                    mesh.Normals.Add(normal);
                }
                int surface = result.SurfaceIds[i / 3];
                MarkEdge(a, b, normal, surface);
                MarkEdge(b, c, normal, surface);
                MarkEdge(c, a, normal, surface);
            }
            foreach (var edge in adjacent.Keys)
            {
                edges.Add(points[edge.A]);
                edges.Add(points[edge.B]);
            }
            if (mesh.TriangleIndices.Count == 0)
                throw new InvalidOperationException("Пустая сетка результата.");
            mesh.Freeze();
            var topology = new MeshGeometry3D
            {
                Positions = new Point3DCollection(points),
                TriangleIndices = new Int32Collection(result.Indices)
            };
            topology.Freeze();
            return new PrimitivePreview(mesh, edges, topology, surfaceIds: result.SurfaceIds, tangentSeams:
                tangentEdges.Select(group => new TangentSeam((group.Key.A, group.Key.B), group.Value, group.Key.Visible)).ToArray());

            void MarkEdge(int a, int b, Vector3D normal, int surface)
            {
                var key = (Math.Min(a, b), Math.Max(a, b));
                if (!adjacent.TryGetValue(key, out var previous))
                {
                    adjacent[key] = (normal, surface);
                    return;
                }
                adjacent.Remove(key);
                // Only draw edges between distinct source faces; triangles within
                // a curved patch are never CAD edges, even if their normals vary.
                if (previous.Surface == surface)
                    return;
                var inherited = InheritedSeam(previous.Surface, surface, points[a], points[b]);
                double dot = Vector3D.DotProduct(previous.Normal, normal);
                if (inherited == null && dot >= 1 - 1e-10)
                    return; // A merged coplanar surface subdivision is not an edge.

                bool curved = ((previous.Surface | surface) & 1) != 0;
                // The native kernel gives us real boundary provenance, but not
                // analytic tangency. Newly created curved junctions use the
                // mesh's 10-degree tolerance; inherited seam fragments retain
                // their classification after clipping or an affine transform.
                if (inherited != null || curved && dot >= Math.Cos(Math.PI / 18))
                {
                    var pair = TangentSeam.Pair(previous.Surface, surface);
                    var group = (pair.A, pair.B, inherited?.Visible ?? true);
                    if (!tangentEdges.TryGetValue(group, out var seam))
                        tangentEdges[group] = seam = new Point3DCollection();
                    seam.Add(points[a]);
                    seam.Add(points[b]);
                }
                else
                {
                    edges.Add(points[a]);
                    edges.Add(points[b]);
                }
            }

            TangentSeam InheritedSeam(int surfaceA, int surfaceB, Point3D a, Point3D b)
            {
                // Compact output IDs are unique between operands. Only two
                // surfaces from the same operand can belong to an inherited
                // seam, and clipping must leave the new line on that seam.
                int offsetA = surfaceA & ~1, offsetB = surfaceB & ~1;
                int operand = result.SurfaceOrigins[offsetA];
                if (operand != result.SurfaceOrigins[offsetB])
                    return null;
                var pair = TangentSeam.Pair(result.SurfaceOrigins[offsetA + 1], result.SurfaceOrigins[offsetB + 1]);
                TangentSeam hidden = null;
                foreach (var seam in inheritedSeams[operand][pair])
                {
                    if (!seam.CoversSegment(a, b))
                        continue;
                    // In an ambiguous overlap, retaining visibility is safer
                    // than hiding a new/visible piece. A partially covered
                    // merged edge also falls back to default classification.
                    if (seam.Visible)
                        return seam;
                    hidden = seam;
                }
                return hidden;
            }
        }
    }
}
