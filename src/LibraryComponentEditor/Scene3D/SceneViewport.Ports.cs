using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private const double PortHitRadius = 9;
        private readonly Dictionary<string, PortGuide> _portGuides = new Dictionary<string, PortGuide>(StringComparer.Ordinal);
        private PortGuide _draftPortGuide;
        private PortGuide _portGhost;
        private string _selectedPort;
        private Brush _selectedPortBrush;

        internal event Action<string> PortSelectionRequested;

        internal void ShowPortMarkers(IEnumerable<(string Name, double[] Values)> placements, string selected, Point3D? draftOrigin)
        {
            var valid = placements.Where(port => port.Values?.Length >= 6).ToArray();
            var names = new HashSet<string>(valid.Select(port => port.Name), StringComparer.Ordinal);
            foreach (var name in _portGuides.Keys.Where(name => !names.Contains(name)).ToArray())
            {
                _portGuides[name].RemoveFrom(PortMarkersOverlay);
                _portGuides.Remove(name);
            }

            _selectedPort = selected;
            foreach (var (name, values) in valid)
            {
                if (!_portGuides.TryGetValue(name, out var guide))
                {
                    guide = new PortGuide(PortMarkersOverlay);
                    _portGuides.Add(name, guide);
                }
                bool isSelected = name == selected;
                guide.SetPlacement(new Point3D(values[0], values[1], values[2]),
                    new Vector3D(values[3], values[4], values[5]),
                    isSelected ? GetSelectedPortBrush() : Brushes.DeepSkyBlue, isSelected ? 1 : 0);
            }

            if (draftOrigin.HasValue && _draftPortGuide == null)
                _draftPortGuide = new PortGuide(PortMarkersOverlay);
            _draftPortGuide?.SetPlacement(draftOrigin, null, GetSelectedPortBrush(), 2);
            RefreshGuides();
        }

        internal void ShowPortGhost(Point3D? origin, Vector3D? axis)
        {
            if (origin.HasValue && _portGhost == null)
                _portGhost = new PortGuide(PortMarkersOverlay, opacity: 0.55);
            if (_portGhost == null)
                return;
            _portGhost.SetPlacement(origin, axis, GetSelectedPortBrush(), 3);
            _portGhost.Refresh(GetGuideProjection());
        }

        private string HitPortMarker(Point point)
        {
            string nearest = null;
            double distance = PortHitRadius * PortHitRadius;
            foreach (var entry in _portGuides)
            {
                double candidate = entry.Value.DistanceSquared(point);
                if (candidate < distance || (candidate == distance && (nearest == null || entry.Key == _selectedPort)))
                {
                    distance = candidate;
                    nearest = entry.Key;
                }
            }
            return nearest;
        }

        private Brush GetSelectedPortBrush()
        {
            if (_selectedPortBrush == null)
            {
                var brush = new SolidColorBrush(SelectedEdges.Color);
                brush.Freeze();
                _selectedPortBrush = brush;
            }
            return _selectedPortBrush;
        }

        private void RefreshPortGuide(ViewportProjection projection)
        {
            foreach (var guide in _portGuides.Values)
                guide.Refresh(projection);
            _draftPortGuide?.Refresh(projection);
            _portGhost?.Refresh(projection);
        }

        private sealed class PortGuide
        {
            private readonly Ellipse _marker;
            private readonly Path _arrow;
            private Point3D? _position;
            private Vector3D? _axis;
            private Point? _origin;
            private (Point From, Point To, Point Left, Point Right)? _arrowPoints;

            internal PortGuide(Canvas canvas, double opacity = 1)
            {
                _arrow = new Path { StrokeThickness = 2, Visibility = Visibility.Collapsed, Opacity = opacity };
                _marker = new Ellipse { Width = 8, Height = 8, Visibility = Visibility.Collapsed, Opacity = opacity };
                canvas.Children.Add(_arrow);
                canvas.Children.Add(_marker);
            }

            internal void RemoveFrom(Canvas canvas)
            {
                canvas.Children.Remove(_arrow);
                canvas.Children.Remove(_marker);
            }

            internal void SetPlacement(Point3D? origin, Vector3D? axis, Brush brush, int layer)
            {
                _position = origin;
                _axis = axis;
                _marker.Fill = _arrow.Stroke = brush;
                Panel.SetZIndex(_arrow, layer * 2);
                Panel.SetZIndex(_marker, layer * 2 + 1);
            }

            internal void Refresh(ViewportProjection projection)
            {
                _arrow.Visibility = _marker.Visibility = Visibility.Collapsed;
                _origin = null;
                _arrowPoints = null;
                if (projection == null || !_position.HasValue)
                    return;

                var origin = _position.Value;
                if (projection.TryProjectLine(origin, origin, out Point point, out _))
                {
                    Canvas.SetLeft(_marker, point.X - _marker.Width / 2);
                    Canvas.SetTop(_marker, point.Y - _marker.Height / 2);
                    _marker.Visibility = Visibility.Visible;
                    _origin = point;
                }

                if (!_axis.HasValue || !projection.TryProjectLine(origin, origin + _axis.Value * 140, out Point start, out Point tip))
                    return;

                Vector direction = tip - start;
                if (direction.Length < 2)
                    return;
                direction.Normalize();
                Vector side = new Vector(-direction.Y, direction.X);
                Point left = tip - direction * 8 + side * 4, right = tip - direction * 8 - side * 4;
                var arrow = new StreamGeometry();
                using (var ctx = arrow.Open())
                {
                    ctx.BeginFigure(start, false, false);
                    ctx.LineTo(tip, true, false);
                    ctx.BeginFigure(left, false, false);
                    ctx.LineTo(tip, true, false);
                    ctx.LineTo(right, true, false);
                }
                arrow.Freeze();
                _arrow.Data = arrow;
                _arrow.Visibility = Visibility.Visible;
                _arrowPoints = (start, tip, left, right);
            }

            internal double DistanceSquared(Point point)
            {
                double distance = _origin.HasValue ? (point - _origin.Value).LengthSquared : double.PositiveInfinity;
                if (_arrowPoints.HasValue)
                {
                    var (from, tip, left, right) = _arrowPoints.Value;
                    distance = Math.Min(distance, SegmentDistanceSquared(point, from, tip));
                    distance = Math.Min(distance, SegmentDistanceSquared(point, left, tip));
                    distance = Math.Min(distance, SegmentDistanceSquared(point, right, tip));
                }
                return distance;
            }

            private static double SegmentDistanceSquared(Point point, Point from, Point to)
            {
                Vector segment = to - from;
                double fraction = Math.Max(0, Math.Min(1, Vector.Multiply(point - from, segment) / segment.LengthSquared));
                return (point - (from + fraction * segment)).LengthSquared;
            }
        }
    }
}
