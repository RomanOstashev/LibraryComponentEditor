using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace LibraryComponentEditor.Scene3D
{
    // Ports and coordinate systems share the same screen-space hit tolerance.
    internal static class ProjectedGuideMarker
    {
        internal const double HitRadius = 9;

        internal static Point? ProjectOrigin(ViewportProjection projection, Point3D? origin) =>
            projection != null && origin.HasValue &&
            projection.TryProjectLine(origin.Value, origin.Value, out Point point, out _)
                ? (Point?)point : null;

        internal static Point? Refresh(Ellipse marker, ViewportProjection projection, Point3D? origin)
        {
            marker.Visibility = Visibility.Collapsed;
            if (!(ProjectOrigin(projection, origin) is Point point))
                return null;

            Canvas.SetLeft(marker, point.X - marker.Width / 2);
            Canvas.SetTop(marker, point.Y - marker.Height / 2);
            marker.Visibility = Visibility.Visible;
            return point;
        }

        internal static double DistanceSquared(Point point, Point? projectedOrigin) =>
            projectedOrigin.HasValue ? (point - projectedOrigin.Value).LengthSquared : double.PositiveInfinity;
    }
}
