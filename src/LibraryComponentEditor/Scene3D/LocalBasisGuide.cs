using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace LibraryComponentEditor.Scene3D
{
    // A fixed-size halo identifies the saved coordinate system even when its
    // axes appear short or overlap in projection. Only the halo is pickable.
    internal sealed class LocalBasisGuide
    {
        private readonly Ellipse _marker;
        private Point? _origin;
        internal string Name { get; private set; }
        internal Point3D[] Segments { get; private set; }

        internal LocalBasisGuide(Canvas canvas)
        {
            _marker = new Ellipse
            {
                Width = 2 * ProjectedGuideMarker.HitRadius,
                Height = 2 * ProjectedGuideMarker.HitRadius,
                StrokeThickness = 1.5,
                Visibility = Visibility.Collapsed
            };
            canvas.Children.Add(_marker);
        }

        internal void RemoveFrom(Canvas canvas) => canvas.Children.Remove(_marker);

        internal void SetPlacement(string name, Point3D[] segments)
        {
            Name = name;
            Segments = segments;
        }

        internal void SetSelected(Brush brush, bool selected)
        {
            _marker.Stroke = selected ? brush : Brushes.DeepSkyBlue;
            Panel.SetZIndex(_marker, selected ? 1 : 0);
        }

        internal void Refresh(ViewportProjection projection) =>
            _origin = ProjectedGuideMarker.Refresh(_marker, projection, Segments[0]);

        internal double DistanceSquared(Point point) => ProjectedGuideMarker.DistanceSquared(point, _origin);
    }
}
