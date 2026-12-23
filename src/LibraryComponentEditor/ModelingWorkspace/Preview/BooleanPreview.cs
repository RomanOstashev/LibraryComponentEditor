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
                        var result = native.Calculate(new NativeBooleanMesh(current.Topology), new NativeBooleanMesh(next.Topology),
                            NativeOperation(operation), repair: true);
                        if (result.Info.Status == 1)
                            current = PrimitivePreview.Empty;
                        else if (result.Info.Status != 0)
                            return (null, "Не удалось вычислить булеву операцию: проверьте геометрию операндов.");
                        else
                            current = FromMesh(result);
                    }
                    return (current, current.IsEmpty ? "Булева операция не оставила объёма." : null);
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

        private static PrimitivePreview FromMesh(NativeBooleanResult result)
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
            var creaseEdges = new Dictionary<(int A, int B), Vector3D>();
            var edges = new Point3DCollection();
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
                MarkEdge(a, b, normal);
                MarkEdge(b, c, normal);
                MarkEdge(c, a, normal);
            }
            foreach (var edge in creaseEdges.Keys)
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
            return new PrimitivePreview(mesh, edges, topology);

            void MarkEdge(int a, int b, Vector3D normal)
            {
                var key = (Math.Min(a, b), Math.Max(a, b));
                if (!creaseEdges.TryGetValue(key, out var previous))
                    creaseEdges[key] = normal;
                else
                {
                    // Ignore triangulation diagonals and smooth cylinder segments; show creases.
                    if (Vector3D.DotProduct(previous, normal) < Math.Cos(Math.PI / 18))
                    {
                        edges.Add(points[a]);
                        edges.Add(points[b]);
                    }
                    creaseEdges.Remove(key);
                }
            }
        }
    }
}
