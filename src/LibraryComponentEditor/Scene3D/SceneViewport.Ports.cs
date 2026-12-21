using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private double[] _portPlacement;

        internal void ShowPortMarker(double[] values)
        {
            _portPlacement = values;
            RefreshGuides();
        }

        private void RefreshPortGuide(ViewportProjection projection)
        {
            PortArrow.Visibility = PortMarker.Visibility = Visibility.Collapsed;
            var p = _portPlacement;
            if (projection == null || p == null)
                return;

            var origin = new Point3D(p[0], p[1], p[2]);
            if (projection.TryProjectLine(origin, origin, out Point point, out _))
            {
                Canvas.SetLeft(PortMarker, point.X - PortMarker.Width / 2);
                Canvas.SetTop(PortMarker, point.Y - PortMarker.Height / 2);
                PortMarker.Visibility = Visibility.Visible;
            }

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
        }
    }
}
