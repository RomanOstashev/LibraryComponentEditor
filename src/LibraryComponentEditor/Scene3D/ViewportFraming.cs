using System;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    internal static class ViewportFraming
    {
        internal static (Point3D Position, Vector3D LookDirection, double FarPlane)? Fit(Rect3D bounds,
            Vector3D direction, double horizontalFieldOfView, double nearPlane, double width, double height)
        {
            var diagonal = new Vector3D(bounds.SizeX, bounds.SizeY, bounds.SizeZ);
            double radius = diagonal.Length * 0.5;
            var center = bounds.Location + diagonal * 0.5;
            direction.Normalize();

            // WPF's FieldOfView is horizontal. Fit a bounding sphere to the tighter view dimension.
            double horizontalTangent = Math.Tan(horizontalFieldOfView * Math.PI / 360);
            double verticalTangent = horizontalTangent * height / width;
            double distance = Math.Max(1.08 * radius / Math.Sin(Math.Atan(Math.Min(horizontalTangent, verticalTangent))),
                radius + 1.08 * nearPlane);
            double far = distance + 1.08 * radius;
            if (!NumericValue.IsFinite(far))
                return null;

            return (center - direction * distance, direction * distance, far);
        }
    }
}
