using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.ModelingWorkspace
{
    // One source-surface pair can have several disconnected seam segments.
    // Keep the visibility together with their geometry so later Booleans can
    // distinguish inherited fragments from newly created edges.
    internal sealed class TangentSeam
    {
        internal TangentSeam((int A, int B) surfaces, Point3DCollection points, bool visible)
        {
            Surfaces = surfaces;
            Points = points;
            Points.Freeze();
            Visible = visible;
        }

        internal (int A, int B) Surfaces { get; }
        internal Point3DCollection Points { get; }
        internal bool Visible { get; }
        internal static (int A, int B) Pair(int a, int b) => (Math.Min(a, b), Math.Max(a, b));

        internal TangentSeam WithVisibility(bool visible) => visible == Visible ? this
            : new TangentSeam(Surfaces, Points, visible);

        internal TangentSeam Transform(Matrix3D matrix) => new TangentSeam(Surfaces,
            new Point3DCollection(Points.Select(point => matrix.Transform(point))), Visible);

        // A subsequent Boolean can clip an inherited segment or join several
        // collinear subdivisions into a longer segment. Inherit only when the
        // new segment lies on the old seam, not merely on the same pair of
        // source faces. The relative rounding tolerance is capped so distant
        // or differently oriented edges are never hidden by a coarse match.
        internal bool CoversSegment(Point3D start, Point3D end)
        {
            var delta = end - start;
            double scale = LargestComponent(delta);
            if (!NumericValue.IsFinite(scale) || scale <= 0)
                return false;
            var direction = delta / scale;
            double lengthSquared = direction.LengthSquared;
            double coordinateScale = Math.Max(LargestComponent(start - new Point3D()), LargestComponent(end - new Point3D()));
            double tolerance = Math.Min(1e-3, Math.Max(1e-7, 16 * 2.2204460492503131e-16 * (coordinateScale / scale)));

            var intervals = new List<(double Start, double End)>();
            for (int i = 0; i < Points.Count; i += 2)
            {
                if (!TryProject(Points[i], out double a) || !TryProject(Points[i + 1], out double b))
                    continue;
                double from = Math.Min(a, b), to = Math.Max(a, b);
                if (to < -tolerance || from > 1 + tolerance)
                    continue;
                if (from <= tolerance && to >= 1 - tolerance)
                    return true;
                intervals.Add((Math.Max(0, from), Math.Min(1, to)));
            }

            double covered = 0;
            foreach (var interval in intervals.OrderBy(interval => interval.Start))
            {
                if (interval.Start > covered + tolerance)
                    return false;
                covered = Math.Max(covered, interval.End);
                if (covered >= 1 - tolerance)
                    return true;
            }
            return false;

            bool TryProject(Point3D point, out double parameter)
            {
                var relative = (point - start) / scale;
                parameter = Vector3D.DotProduct(relative, direction) / lengthSquared;
                return NumericValue.IsFinite(parameter) &&
                    (relative - parameter * direction).LengthSquared <= tolerance * tolerance;
            }
        }

        private static double LargestComponent(Vector3D value) =>
            Math.Max(Math.Abs(value.X), Math.Max(Math.Abs(value.Y), Math.Abs(value.Z)));
    }
}
