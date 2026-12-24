using System;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    // STDL's Placement3D is a right-handed local frame defined by a point, Z and X.
    // Normalize directions separately to avoid overflow in their cross product.
    internal static class PlacementBasis
    {
        internal const int ValueCount = 9;
        internal static readonly double[] Identity = { 0, 0, 0, 0, 0, 1, 1, 0, 0 };

        internal static bool TryAxes(double[] values, out double[] x, out double[] y, out double[] z)
        {
            x = y = z = null;
            if (values == null || values.Length != ValueCount || !values.All(NumericValue.IsFinite))
                return false;
            z = Normalized(values.Skip(3).Take(3).ToArray());
            x = Normalized(values.Skip(6).Take(3).ToArray());
            if (z == null || x == null)
                return false;
            var cross = Cross(z, x);
            if (cross.Sum(v => v * v) <= 1e-24)
                return false; // zero or effectively parallel vectors
            y = Normalized(cross);
            x = Normalized(Cross(y, z));
            return true;
        }

        internal static bool IsValid(double[] values) => TryAxes(values, out _, out _, out _);

        private static double[] Cross(double[] a, double[] b) =>
            new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };

        private static double[] Normalized(double[] vector)
        {
            double scale = vector.Max(Math.Abs);
            if (scale == 0 || !NumericValue.IsFinite(scale))
                return null;
            var scaled = vector.Select(v => v / scale).ToArray();
            double norm = Math.Sqrt(scaled.Sum(v => v * v));
            return scaled.Select(v => v / norm).ToArray();
        }
    }
}
