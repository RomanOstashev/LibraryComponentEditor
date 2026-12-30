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
            if (!LuaPrimitiveSignatures.IsBoolean(operation))
                return (null, $"Неподдерживаемая булева операция: {operation}.");
            if (!LuaPrimitiveSignatures.ValidBooleanCount(operation, operands.Count))
                return (null, $"Операция {operation}: недопустимое число операндов ({operands.Count}). "
                    + (operation == LuaPrimitiveSignatures.UniteOperation ? "Выберите не менее двух тел." : "Выберите два тела."));
            if (operands.Any(mesh => mesh == null))
                return (null, "Не удалось построить сетку операнда. Проверьте геометрию выбранных тел.");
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
                            return (null, "Не удалось вычислить булеву операцию. Проверьте геометрию операндов.");
                        else
                            current = FromMesh(result, current, next);
                    }
                    // Even if an empty operand leaves the other mesh intact, this is a
                    // new result. Only existing seam visibility is inherited, not
                    // a blanket flag that would hide newly created seams.
                    var preview = current.TangentSeams.Count == 0 ? current.WithTangentVisibility(true) : current;
                    return (preview, current.IsEmpty ? "Результат булевой операции не содержит объёма." : null);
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
            if (points.Any(point => !NumericValue.AreFinite(point.X, point.Y, point.Z)))
                throw new InvalidOperationException("Некорректные координаты сетки.");
            var mesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection(),
                Normals = new Vector3DCollection(),
                TriangleIndices = new Int32Collection()
            };
            if (result.SurfaceIds.Length != result.Indices.Length / 3 || result.SurfaceIds.Any(id => id < 0))
                throw new InvalidOperationException("Некорректные идентификаторы граней.");
            var boundaries = new BooleanPreviewEdges(result, points, left, right);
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
                boundaries.AddTriangle(a, b, c, normal, surface);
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
            return new PrimitivePreview(mesh, boundaries.CompleteSharpEdges(), topology, surfaceIds: result.SurfaceIds,
                tangentSeams: boundaries.TangentSeams());
        }
    }
}
