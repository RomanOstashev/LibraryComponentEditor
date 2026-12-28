using LibraryComponentEditor.ModelingWorkspace;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;

namespace LceBooleanPrototype
{
    internal static class ProbeMeshValidation
    {
        internal static bool Matches(NativeBooleanResult result)
        {
            var info = result.Info;
            if (info.Status != 0)
                return result.Points.Length == 0 && result.Indices.Length == 0 && result.SurfaceIds.Length == 0 && result.SurfaceOrigins.Length == 0;
            if (info.Vertices <= 0 || info.Triangles <= 0 ||
                result.Points.LongLength != 3L * info.Vertices || result.Indices.LongLength != 3L * info.Triangles ||
                result.SurfaceIds.Length != info.Triangles || result.SurfaceOrigins.Length == 0 || (result.SurfaceOrigins.Length & 1) != 0 ||
                result.SurfaceIds.Any(id => id < 0 || id / 2 >= result.SurfaceOrigins.Length / 2 || (id & 1) != (result.SurfaceOrigins[(id / 2) * 2 + 1] & 1)) ||
                Enumerable.Range(0, result.SurfaceOrigins.Length / 2).Any(i =>
                    (result.SurfaceOrigins[2 * i] != 0 && result.SurfaceOrigins[2 * i] != 1) || result.SurfaceOrigins[2 * i + 1] < 0) ||
                !result.Points.All(p => !double.IsNaN(p) && !double.IsInfinity(p)) ||
                !result.Indices.All(i => i >= 0 && i < info.Vertices)) return false;

            var origin = Point(result.Points, 0);
            var min = origin;
            var max = origin;
            for (int i = 1; i < info.Vertices; i++)
            {
                var point = Point(result.Points, i);
                min = new Point3D(Math.Min(min.X, point.X), Math.Min(min.Y, point.Y), Math.Min(min.Z, point.Z));
                max = new Point3D(Math.Max(max.X, point.X), Math.Max(max.Y, point.Y), Math.Max(max.Z, point.Z));
            }
            var bounds = max - min;
            if (!Near(bounds.X, info.SizeX) || !Near(bounds.Y, info.SizeY) || !Near(bounds.Z, info.SizeZ)) return false;

            var edges = new HashSet<(int From, int To)>();
            double sixVolume = 0;
            for (int i = 0; i < result.Indices.Length; i += 3)
            {
                int a = result.Indices[i], b = result.Indices[i + 1], c = result.Indices[i + 2];
                if (a == b || b == c || c == a || !edges.Add((a, b)) || !edges.Add((b, c)) || !edges.Add((c, a))) return false;
                var va = Point(result.Points, a) - origin;
                var vb = Point(result.Points, b) - origin;
                var vc = Point(result.Points, c) - origin;
                sixVolume += Vector3D.DotProduct(va, Vector3D.CrossProduct(vb, vc));
            }

            // Recompute from the copied mesh, not only the native metadata.
            double volume = sixVolume / 6;
            return edges.All(edge => edges.Contains((edge.To, edge.From))) &&
                volume > 0 && Math.Abs(volume - info.Volume) <= Math.Max(0.001, info.Volume * 1e-6);
        }

        private static bool Near(double actual, double expected) => Math.Abs(actual - expected) < 1e-6;

        private static Point3D Point(double[] points, int index) =>
            new Point3D(points[3 * index], points[3 * index + 1], points[3 * index + 2]);

        internal static bool RejectsCorruptCopies(NativeBooleanResult reference)
        {
            if (reference.Info.Status != 0 || !Matches(reference)) return false;
            var flattened = (double[])reference.Points.Clone();
            for (int i = 1; i < flattened.Length; i += 3) flattened[i] = 0;
            var reversed = (int[])reference.Indices.Clone();
            for (int i = 0; i < reversed.Length; i += 3)
            {
                int first = reversed[i];
                reversed[i] = reversed[i + 1];
                reversed[i + 1] = first;
            }
            return !Matches(new NativeBooleanResult(reference.Info, flattened, reference.Indices, reference.SurfaceIds, reference.SurfaceOrigins)) &&
                !Matches(new NativeBooleanResult(reference.Info, reference.Points, reversed, reference.SurfaceIds, reference.SurfaceOrigins));
        }
    }
}
