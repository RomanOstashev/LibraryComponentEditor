using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    // Geometry validation and cap triangulation are shared by the headless
    // evaluator, visual preview and port placement; never execute Lua here.
    internal sealed class PrismPolygon
    {
        private const double Epsilon = 1e-12;
        private readonly (double X, double Y)[] _normalized;
        private readonly double _minX, _minY, _scale;

        private PrismPolygon((double X, double Y)[] points, (double X, double Y)[] normalized,
            double minX, double minY, double scale, int[] triangles)
        {
            Points = points;
            _normalized = normalized;
            _minX = minX;
            _minY = minY;
            _scale = scale;
            Triangles = triangles;
        }

        // Always CCW for meshing; Lua retains the user's original order.
        internal (double X, double Y)[] Points { get; }
        internal int[] Triangles { get; }

        internal static bool TryCreate(double[] values, out PrismPolygon polygon, out string error)
        {
            polygon = null;
            error = "Призма: нужно от 3 до 256 вершин и положительная высота.";
            int dimensions = values.Length - 3;
            if (!LuaPrimitiveSignatures.IsPrismDimensionCount(dimensions) || !values.All(NumericValue.IsFinite) || values[0] <= 0)
                return false;
            var points = Enumerable.Range(0, (dimensions - 1) / 2)
                .Select(i => (X: values[1 + 2 * i], Y: values[2 + 2 * i])).ToArray();
            error = "Призма: основание вырождено или размеры выходят за допустимый диапазон.";
            double originZ = values[dimensions + 2];
            if (!NumericValue.IsFinite(originZ + values[0]) || originZ + values[0] == originZ
                || !TryNormalize(points, out var xy, out double minX, out double minY, out double scale))
                return false;
            if (!ValidateBoundary(xy, out error))
                return false;
            int n = xy.Length;

            double area = 0;
            for (int i = 0; i < n; i++)
                area += xy[i].Item1 * xy[(i + 1) % n].Item2 - xy[(i + 1) % n].Item1 * xy[i].Item2;
            if (Math.Abs(area) <= Epsilon)
                return false;
            if (area < 0)
            {
                Array.Reverse(points);
                Array.Reverse(xy);
            }

            if (!TryTriangulate(xy, out var triangles))
                return false;

            // The preview uses actual double coordinates after adding the
            // placement. A finite origin can still collapse adjacent vertices
            // or reverse a cap triangle when the local extent is below its ULP.
            if (!ValidatePlacedBoundary(points, triangles, values[dimensions], values[dimensions + 1]))
            {
                error = "Призма: координаты положения приводят к вырождению основания.";
                return false;
            }
            polygon = new PrismPolygon(points, xy, minX, minY, scale, triangles);
            error = null;
            return true;
        }

        private static bool TryNormalize((double X, double Y)[] points, out (double X, double Y)[] xy,
            out double minX, out double minY, out double scale)
        {
            xy = null;
            minX = points.Min(p => p.X);
            minY = points.Min(p => p.Y);
            scale = Math.Max(points.Max(p => p.X) - minX, points.Max(p => p.Y) - minY);
            if (!points.All(p => NumericValue.IsFinite(p.X) && NumericValue.IsFinite(p.Y))
                || !NumericValue.IsFinite(scale) || scale <= 0)
                return false;
            double x0 = minX, y0 = minY, divisor = scale;
            xy = points.Select(p => ((p.X - x0) / divisor, (p.Y - y0) / divisor)).ToArray();
            return true;
        }

        private static bool ValidatePlacedBoundary((double X, double Y)[] points, int[] triangles, double originX, double originY)
        {
            // Validate the same XY coordinates used by the renderer. Origin Z
            // and extrusion height are validated separately.
            if (originX == 0 && originY == 0)
                return true;
            var placed = points.Select(p => (p.X + originX, p.Y + originY)).ToArray();
            if (!TryNormalize(placed, out var xy, out _, out _, out _) || !ValidateBoundary(xy, out _))
                return false;
            for (int i = 0; i < triangles.Length; i += 3)
                if (Cross(xy[triangles[i]], xy[triangles[i + 1]], xy[triangles[i + 2]]) <= Epsilon)
                    return false;
            return true;
        }

        private static bool ValidateBoundary((double X, double Y)[] xy, out string error)
        {
            int n = xy.Length;
            error = "Призма: основание вырождено или размеры выходят за допустимый диапазон.";
            for (int i = 0; i < n; i++)
            {
                var a = xy[i]; var b = xy[(i + 1) % n]; var c = xy[(i + 2) % n];
                double dx = b.Item1 - a.Item1, dy = b.Item2 - a.Item2;
                if (dx * dx + dy * dy <= Epsilon * Epsilon)
                    return false;
                // Adjacent edges may be collinear, but not overlap/backtrack.
                if (Math.Abs(Cross(a, b, c)) <= Epsilon
                    && dx * (c.Item1 - b.Item1) + dy * (c.Item2 - b.Item2) < 0)
                    return false;
            }

            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    if (j == i + 1 || i == 0 && j == n - 1)
                        continue;
                    if (Intersects(xy[i], xy[(i + 1) % n], xy[j], xy[(j + 1) % n]))
                    {
                        error = "Призма: стороны основания пересекаются или касаются. Измените порядок или координаты вершин.";
                        return false;
                    }
                }

            return true;
        }

        private static bool TryTriangulate((double X, double Y)[] xy, out int[] triangles)
        {
            triangles = null;
            var ring = Enumerable.Range(0, xy.Length).ToList();
            var result = new List<int>((xy.Length - 2) * 3);
            // Ear clipping, including concave simple polygons. All original
            // boundary vertices participate in cap triangles and side faces.
            while (ring.Count > 3)
            {
                bool removed = false;
                for (int i = 0; i < ring.Count; i++)
                {
                    int a = ring[(i + ring.Count - 1) % ring.Count], b = ring[i], c = ring[(i + 1) % ring.Count];
                    if (Cross(xy[a], xy[b], xy[c]) <= Epsilon
                        || ring.Any(k => k != a && k != b && k != c && InTriangle(xy[k], xy[a], xy[b], xy[c])))
                        continue;
                    result.AddRange(new[] { a, b, c });
                    ring.RemoveAt(i);
                    removed = true;
                    break;
                }
                if (!removed)
                    return false;
            }
            if (Cross(xy[ring[0]], xy[ring[1]], xy[ring[2]]) <= Epsilon)
                return false;
            result.AddRange(ring);
            triangles = result.ToArray();
            return true;
        }

        internal bool Contains(double x, double y)
        {
            var p = ((x - _minX) / _scale, (y - _minY) / _scale);
            for (int i = 0; i < Triangles.Length; i += 3)
                if (InTriangle(p, _normalized[Triangles[i]], _normalized[Triangles[i + 1]], _normalized[Triangles[i + 2]]))
                    return true;
            return false;
        }

        internal (double X, double Y) Centroid()
        {
            double x = 0, y = 0, weight = 0;
            for (int i = 0; i < Triangles.Length; i += 3)
            {
                var a = _normalized[Triangles[i]]; var b = _normalized[Triangles[i + 1]]; var c = _normalized[Triangles[i + 2]];
                double w = Cross(a, b, c);
                x += (a.X + b.X + c.X) / 3 * w;
                y += (a.Y + b.Y + c.Y) / 3 * w;
                weight += w;
            }
            return (_minX + x / weight * _scale, _minY + y / weight * _scale);
        }

        private static double Cross((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) =>
            (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

        private static bool InTriangle((double X, double Y) p, (double X, double Y) a,
            (double X, double Y) b, (double X, double Y) c) =>
            Cross(a, b, p) >= -Epsilon && Cross(b, c, p) >= -Epsilon && Cross(c, a, p) >= -Epsilon;

        private static bool Intersects((double X, double Y) a, (double X, double Y) b,
            (double X, double Y) c, (double X, double Y) d)
        {
            double abC = Cross(a, b, c), abD = Cross(a, b, d);
            double cdA = Cross(c, d, a), cdB = Cross(c, d, b);
            bool Opposite(double x, double y) => x > Epsilon && y < -Epsilon || x < -Epsilon && y > Epsilon;
            bool OnSegment((double X, double Y) p, (double X, double Y) u, (double X, double Y) v, double cross) =>
                Math.Abs(cross) <= Epsilon && p.X >= Math.Min(u.X, v.X) - Epsilon && p.X <= Math.Max(u.X, v.X) + Epsilon
                && p.Y >= Math.Min(u.Y, v.Y) - Epsilon && p.Y <= Math.Max(u.Y, v.Y) + Epsilon;
            return Opposite(abC, abD) && Opposite(cdA, cdB) || OnSegment(c, a, b, abC)
                || OnSegment(d, a, b, abD) || OnSegment(a, c, d, cdA) || OnSegment(b, c, d, cdB);
        }
    }
}
