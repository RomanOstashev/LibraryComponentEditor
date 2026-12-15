using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    public sealed class WorkPlaneGrid : FrameworkElement
    {
        private const int HalfSize = 3000;
        internal const int MinorSpacing = 100;
        private const int MajorSpacing = 1000;

        private ProjectionCamera _camera;
        private Pen _minorPen;
        private Pen _majorPen;
        internal Point3D? SnapPoint { get; private set; }

        internal void ShowSnapPoint(Point3D? point)
        {
            if (SnapPoint == point)
                return;
            SnapPoint = point;
            InvalidateVisual();
        }

        internal Point3DCollection MinorLines { get; } = new Point3DCollection();
        internal Point3DCollection MajorLines { get; } = new Point3DCollection();

        public WorkPlaneGrid()
        {
            for (int coordinate = -HalfSize; coordinate <= HalfSize; coordinate += MinorSpacing)
            {
                var lines = coordinate % MajorSpacing == 0 ? MajorLines : MinorLines;
                lines.Add(new Point3D(coordinate, -HalfSize, 0));
                lines.Add(new Point3D(coordinate, HalfSize, 0));
                lines.Add(new Point3D(-HalfSize, coordinate, 0));
                lines.Add(new Point3D(HalfSize, coordinate, 0));
            }

            MinorLines.Freeze();
            MajorLines.Freeze();
        }

        internal void SetLineColor(Color color)
        {
            var brush = new SolidColorBrush(color);
            _minorPen = CreatePen(brush, 0.6);
            _majorPen = CreatePen(brush, 1.1);
            InvalidateVisual();
        }

        internal void Refresh(ProjectionCamera camera)
        {
            _camera = camera;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            if (_camera == null || _minorPen == null || RenderSize.Width <= 0 || RenderSize.Height <= 0)
                return;

            var projection = new ViewportProjection(_camera, RenderSize);
            DrawLines(drawing, projection, MinorLines, _minorPen);
            DrawLines(drawing, projection, MajorLines, _majorPen);
            if (SnapPoint is Point3D point && projection.TryProjectLine(point, point, out Point screen, out _))
                drawing.DrawEllipse(Brushes.DarkOrange, null, screen, 4, 4);
        }

        private static Pen CreatePen(Brush brush, double thickness)
        {
            var pen = new Pen(brush, thickness);
            pen.Freeze();
            return pen;
        }

        private static void DrawLines(DrawingContext drawing, ViewportProjection projection, Point3DCollection lines, Pen pen)
        {
            for (int i = 0; i < lines.Count; i += 2)
            {
                if (projection.TryProjectLine(lines[i], lines[i + 1], out var start, out var end))
                    drawing.DrawLine(pen, start, end);
            }
        }
    }
}
