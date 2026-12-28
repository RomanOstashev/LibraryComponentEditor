using System.Windows;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    // The projected origin supplies an invisible hit area. The only rendered
    // parts of a coordinate system are its colored axes and selection outline.
    internal sealed class LocalBasisGuide
    {
        private Point? _origin;
        internal string Name { get; private set; }
        internal Point3D[] Segments { get; private set; }

        internal void SetPlacement(string name, Point3D[] segments)
        {
            Name = name;
            Segments = segments;
        }

        internal void Refresh(ViewportProjection projection) =>
            _origin = ProjectedGuideMarker.ProjectOrigin(projection, Segments[0]);

        internal double DistanceSquared(Point point) => ProjectedGuideMarker.DistanceSquared(point, _origin);
    }
}
