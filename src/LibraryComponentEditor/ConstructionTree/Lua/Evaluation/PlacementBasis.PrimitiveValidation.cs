using System;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static partial class PlacementBasis
    {
        // A visible 300 mm frame does not guarantee its smaller bodies remain
        // three-dimensional after double-precision placement. Test the actual
        // transformed base and height, in the local directions (not world XYZ).
        internal static bool PreservesPrimitive(string operation, double[] values, double[] basis)
        {
            if (!TryAxes(basis, out var x, out var y, out var z))
                return false;
            var dimensions = LuaPrimitiveSignatures.DimensionCount(operation, values.Length);
            if (!LuaPrimitiveSignatures.SupportsNamedPlacement(operation) ||
                values.Length != dimensions + 3 || !values.All(NumericValue.IsFinite))
                return false;

            double[] Point(double u, double v, double w) => Enumerable.Range(0, 3)
                .Select(i => u * x[i] + v * y[i] + w * z[i] + basis[i]).ToArray();

            bool HasVolume(double[] a, double[] b, double[] c, double[] top)
            {
                if (!a.Concat(b).Concat(c).Concat(top).All(NumericValue.IsFinite))
                    return false;
                var ab = Normalized(Difference(b, a));
                var ac = Normalized(Difference(c, a));
                var at = Normalized(Difference(top, a));
                // Scale each vector separately to avoid overflow/underflow; no
                // absolute volume threshold that would reject legitimate tiny solids.
                if (ab == null || ac == null || at == null)
                    return false;
                var normal = Normalized(Cross(ab, ac));
                return normal != null && normal.Zip(at, (left, right) => left * right).Sum() > 0;
            }

            if (operation == LuaPrimitiveSignatures.PrismOperation)
            {
                var local = (double[])values.Clone();
                Array.Clear(local, dimensions, 3);
                if (!PrismPolygon.TryCreate(local, out var polygon, out _))
                    return false;

                var bottom = polygon.Points.Select(p => Point(p.X, p.Y, 0)).ToArray();
                var top = polygon.Points.Select(p => Point(p.X, p.Y, local[0])).ToArray();
                for (int i = 0; i < polygon.Triangles.Length; i += 3)
                {
                    int a = polygon.Triangles[i], b = polygon.Triangles[i + 1], c = polygon.Triangles[i + 2];
                    if (!HasVolume(bottom[a], bottom[b], bottom[c], top[a]) ||
                        !HasVolume(top[a], top[c], top[b], bottom[a]))
                        return false;
                }
                return true;
            }

            bool rounded = LuaPrimitiveSignatures.HasCircularBase(operation) || operation == LuaPrimitiveSignatures.EllipticalCylinderOperation;
            var (halfX, halfY) = LuaPrimitiveSignatures.BaseHalfExtents(operation, values);
            double height = values[dimensions - 1];
            if (halfX <= 0 || halfY <= 0 || height <= 0)
                return false;
            double[][] BoundaryAt(double w) => rounded
                ? new[] { Point(-halfX, 0, w), Point(0, -halfY, w), Point(halfX, 0, w), Point(0, halfY, w) }
                : new[] { Point(-halfX, -halfY, w), Point(halfX, -halfY, w), Point(halfX, halfY, w), Point(-halfX, halfY, w) };
            var basePoints = BoundaryAt(0);
            var apex = Point(0, 0, height);
            if (!HasVolume(basePoints[0], basePoints[1], basePoints[2], apex) ||
                !HasVolume(basePoints[0], basePoints[2], basePoints[3], apex))
                return false;
            if (operation == LuaPrimitiveSignatures.ConeOperation || operation == LuaPrimitiveSignatures.PyramidOperation)
                return true;
            var topPoints = BoundaryAt(height);
            return HasVolume(topPoints[0], topPoints[2], topPoints[1], basePoints[0]) &&
                HasVolume(topPoints[0], topPoints[3], topPoints[2], basePoints[0]);
        }

        private static double[] Difference(double[] left, double[] right) =>
            Enumerable.Range(0, 3).Select(i => left[i] - right[i]).ToArray();
    }
}
