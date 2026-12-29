using System;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    internal static class ViewportFraming
    {
        private static bool TryFrameBounds(Rect3D bounds, Vector3D direction, double nearPlane, double width, double height,
            out Point3D center, out Vector3D unit, out double radius)
        {
            center = default;
            unit = direction;
            radius = 0;
            if (bounds.IsEmpty || width <= 0 || height <= 0 || !NumericValue.IsFinite(nearPlane) || nearPlane <= 0)
                return false;
            var diagonal = new Vector3D(bounds.SizeX, bounds.SizeY, bounds.SizeZ);
            radius = diagonal.Length * 0.5;
            center = bounds.Location + diagonal * 0.5;
            unit.Normalize();
            return NumericValue.IsFinite(radius) && Finite(center) && Finite(unit);
        }

        internal static (Point3D Position, Vector3D LookDirection, double FarPlane, double Width)? FitOrthographic(
            Rect3D bounds, Vector3D direction, double nearPlane, double width, double height)
        {
            if (!TryFrameBounds(bounds, direction, nearPlane, width, height, out var center, out var unit, out double radius))
                return null;

            // OrthographicCamera.Width is the horizontal span. The bounding
            // sphere must fit the tighter screen dimension, just as in perspective.
            double span = Math.Max(1, 2 * 1.08 * radius / Math.Min(1, height / width));
            double distance = Math.Max(1.08 * nearPlane, 1.08 * radius + nearPlane);
            double far = distance + 1.08 * radius + nearPlane;
            var position = center - unit * distance;
            var look = unit * distance;
            if (!NumericValue.IsFinite(span) || !NumericValue.IsFinite(far)
                || !Finite(position) || !Finite(look))
                return null;
            return (position, look, far, span);
        }

        private static bool Finite(Point3D point) =>
            NumericValue.IsFinite(point.X) && NumericValue.IsFinite(point.Y) && NumericValue.IsFinite(point.Z);

        private static bool Finite(Vector3D vector) =>
            NumericValue.IsFinite(vector.X) && NumericValue.IsFinite(vector.Y) && NumericValue.IsFinite(vector.Z);

        internal static (Point3D Position, Vector3D LookDirection, double FarPlane)? Fit(Rect3D bounds,
            Vector3D direction, double horizontalFieldOfView, double nearPlane, double width, double height)
        {
            if (!TryFrameBounds(bounds, direction, nearPlane, width, height, out var center, out var unit, out double radius))
                return null;

            // WPF's FieldOfView is horizontal. Fit a bounding sphere to the tighter view dimension.
            double horizontalTangent = Math.Tan(horizontalFieldOfView * Math.PI / 360);
            double verticalTangent = horizontalTangent * height / width;
            double distance = Math.Max(1.08 * radius / Math.Sin(Math.Atan(Math.Min(horizontalTangent, verticalTangent))),
                radius + 1.08 * nearPlane);
            double far = distance + 1.08 * radius;
            var position = center - unit * distance;
            var look = unit * distance;
            if (!NumericValue.IsFinite(far) || !Finite(position) || !Finite(look))
                return null;

            return (position, look, far);
        }
    }
}
