using System;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    // STDL's Placement3D is a right-handed local frame defined by a point, Z and X.
    // Normalize directions separately to avoid overflow in their cross product.
    internal static partial class PlacementBasis
    {
        internal const int ValueCount = 9;
        internal const double AxisPreviewLength = 300d;
        private static readonly double[][] PresetDirections =
        {
            new[] { 0d, 0, 1, 1, 0, 0 },
            new[] { 0d, -1, 0, 1, 0, 0 },
            new[] { 1d, 0, 0, 0, 1, 0 }
        };

        internal static double[] Identity => new double[3].Concat(PresetDirections[0]).ToArray();
        internal static int PresetCount => PresetDirections.Length;
        internal static double[] DirectionsForPreset(int index) => (double[])PresetDirections[index].Clone();
        internal static int PresetIndex(double[] directions)
        {
            int index = Array.FindIndex(PresetDirections, preset => preset.SequenceEqual(directions));
            return index < 0 ? PresetCount : index;
        }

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
            // Reject origins where adding a full display axis rounds back to the
            // origin or overflows; an invisible axis is not a valid preview.
            return HasVisibleEndpoint(values, x) && HasVisibleEndpoint(values, y) && HasVisibleEndpoint(values, z);
        }

        private static bool HasVisibleEndpoint(double[] origin, double[] axis)
        {
            var end = Enumerable.Range(0, 3).Select(i => origin[i] + AxisPreviewLength * axis[i]).ToArray();
            return end.All(NumericValue.IsFinite) && Enumerable.Range(0, 3).Any(i => end[i] != origin[i]);
        }

        internal static double[] Transform(double[] basis, string operation, double[] args)
        {
            if (!IsValid(basis) || args == null)
                return null;
            var result = (double[])basis.Clone();
            if (operation == LuaPrimitiveSignatures.CloneOperation)
                return result;
            if (operation == LuaPrimitiveSignatures.ShiftOperation && args.Length == 3)
                for (int i = 0; i < 3; i++)
                    result[i] += args[i];
            else if (operation == LuaPrimitiveSignatures.RotateOperation && args.Length == 7)
            {
                var axis = Normalized(args.Skip(3).Take(3).ToArray());
                if (axis == null)
                    return null;
                double angle = args[6] % 360d;
                double radians = angle * (Math.PI / 180d);
                double cos = Math.Cos(radians), sin = Math.Sin(radians);
                // Keep exact coordinate-axis quarter turns exact, as for Solid meshes.
                if (axis.Count(v => Math.Abs(v) == 1d) == 1 && axis.Count(v => v == 0d) == 2 && angle % 90d == 0)
                {
                    int quarter = (int)((angle + 360d) % 360d / 90d);
                    cos = quarter == 0 ? 1 : quarter == 2 ? -1 : 0;
                    sin = quarter == 1 ? 1 : quarter == 3 ? -1 : 0;
                }
                for (int start = 0; start < ValueCount; start += 3)
                {
                    var v = Enumerable.Range(0, 3).Select(i => basis[start + i] - (start == 0 ? args[i] : 0)).ToArray();
                    var cross = Cross(axis, v);
                    double dot = Enumerable.Range(0, 3).Sum(i => axis[i] * v[i]);
                    for (int i = 0; i < 3; i++)
                        result[start + i] = v[i] * cos + cross[i] * sin + axis[i] * dot * (1 - cos) + (start == 0 ? args[i] : 0);
                }
            }
            else return null;
            return IsValid(result) ? result : null;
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
