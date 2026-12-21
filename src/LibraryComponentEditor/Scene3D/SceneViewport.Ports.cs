using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private double[] _portPlacement;
        private Point3D? _draftPortOrigin;
        private Point? _portHitOrigin;
        private (Point From, Point To)? _portHitArrow;
        private const double PortHitRadius = 9;

        internal event Action PortSelectionRequested;

        private bool HitsPortMarker(Point point)
        {
            if (_portHitOrigin is Point origin && (point - origin).LengthSquared <= PortHitRadius * PortHitRadius)
                return true;
            if (!_portHitArrow.HasValue)
                return false;
            var (from, to) = _portHitArrow.Value;
            Vector segment = to - from;
            double fraction = Math.Max(0, Math.Min(1, Vector.Multiply(point - from, segment) / segment.LengthSquared));
            return (point - (from + fraction * segment)).LengthSquared <= PortHitRadius * PortHitRadius;
        }

        private Brush _selectedPortBrush;

        internal void ShowPortMarker(double[] values, Point3D? draftOrigin, bool selected)
        {
            if (_selectedPortBrush == null)
            {
                var brush = new SolidColorBrush(SelectedEdges.Color);
                brush.Freeze();
                _selectedPortBrush = brush;
            }
            PortMarker.Fill = PortArrow.Stroke = selected ? _selectedPortBrush : Brushes.DeepSkyBlue;
            _portPlacement = values;
            _draftPortOrigin = draftOrigin;
            RefreshGuides();
        }

        private void RefreshPortGuide(ViewportProjection projection)
        {
            PortArrow.Visibility = PortMarker.Visibility = Visibility.Collapsed;
            _portHitOrigin = null;
            _portHitArrow = null;
            var p = _portPlacement;
            if (projection == null || (!_draftPortOrigin.HasValue && p == null))
                return;

            var origin = _draftPortOrigin ?? new Point3D(p[0], p[1], p[2]);
            if (projection.TryProjectLine(origin, origin, out Point point, out _))
            {
                Canvas.SetLeft(PortMarker, point.X - PortMarker.Width / 2);
                Canvas.SetTop(PortMarker, point.Y - PortMarker.Height / 2);
                PortMarker.Visibility = Visibility.Visible;
                if (!_draftPortOrigin.HasValue)
                    _portHitOrigin = point;
            }

            if (_draftPortOrigin.HasValue)
                return;

            var end = origin + new Vector3D(p[3], p[4], p[5]) * 140;
            if (!projection.TryProjectLine(origin, end, out Point start, out Point tip))
                return;
            Vector direction = tip - start;
            if (direction.Length < 2)
                return;
            direction.Normalize();
            Vector side = new Vector(-direction.Y, direction.X);
            var arrow = new StreamGeometry();
            using (var ctx = arrow.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.LineTo(tip, true, false);
                ctx.BeginFigure(tip - direction * 8 + side * 4, false, false);
                ctx.LineTo(tip, true, false);
                ctx.LineTo(tip - direction * 8 - side * 4, true, false);
            }
            arrow.Freeze();
            PortArrow.Data = arrow;
            PortArrow.Visibility = Visibility.Visible;
            _portHitArrow = (start, tip);
        }
    }
}
