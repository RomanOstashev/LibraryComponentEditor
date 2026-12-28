using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private (Point3D Point, bool Active)[] _scalePoints = Array.Empty<(Point3D, bool)>();

        internal void ShowScalePoints(IEnumerable<(Point3D Point, bool Active)> points)
        {
            _scalePoints = points.GroupBy(point => point.Point)
                .Select(group => (group.Key, group.Any(point => point.Active))).ToArray();
            while (ScalePointsOverlay.Children.Count > _scalePoints.Length)
                ScalePointsOverlay.Children.RemoveAt(ScalePointsOverlay.Children.Count - 1);
            while (ScalePointsOverlay.Children.Count < _scalePoints.Length)
                ScalePointsOverlay.Children.Add(new Ellipse { Width = 10, Height = 10,
                    Stroke = Brushes.Black, StrokeThickness = 1, IsHitTestVisible = false });
            for (int i = 0; i < _scalePoints.Length; i++)
                ((Ellipse)ScalePointsOverlay.Children[i]).Fill = _scalePoints[i].Active ? GetSelectedGuideBrush() : Brushes.Gold;
            RefreshScalePointGuides(GetGuideProjection());
        }

        private void RefreshScalePointGuides(ViewportProjection projection)
        {
            for (int i = 0; i < _scalePoints.Length; i++)
                ProjectedGuideMarker.Refresh((Ellipse)ScalePointsOverlay.Children[i], projection, _scalePoints[i].Point);
        }
    }
}
