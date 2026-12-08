using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace LibraryComponentEditor.Scene3D
{
    public sealed class WorkPlaneGrid : FrameworkElement
    {
        private const int HalfSize = 3000;
        private const int MinorSpacing = 100;
        private const int MajorSpacing = 1000;

        private ProjectionCamera _camera;
        private Pen _minorPen;
        private Pen _majorPen;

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
            _minorPen = new Pen(brush, 0.6);
            _majorPen = new Pen(brush, 1.1);
            _minorPen.Freeze();
            _majorPen.Freeze();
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

            var transform = _camera.GetTotalTransform(RenderSize.Width / RenderSize.Height);
            DrawLines(drawing, transform, MinorLines, _minorPen);
            DrawLines(drawing, transform, MajorLines, _majorPen);
        }

        private void DrawLines(DrawingContext drawing, Matrix3D transform, Point3DCollection lines, Pen pen)
        {
            for (int i = 0; i < lines.Count; i += 2)
            {
                var start = transform.Transform(new Point4D(lines[i].X, lines[i].Y, lines[i].Z, 1));
                var end = transform.Transform(new Point4D(lines[i + 1].X, lines[i + 1].Y, lines[i + 1].Z, 1));
                double from = 0;
                double to = 1;

                // Clip in homogeneous coordinates before dividing by W, including when a line crosses the near plane.
                if (ClipToBoundary(start.Z, end.Z, ref from, ref to) &&
                    ClipToBoundary(start.W - start.Z, end.W - end.Z, ref from, ref to) &&
                    ClipToBoundary(start.W + start.X, end.W + end.X, ref from, ref to) &&
                    ClipToBoundary(start.W - start.X, end.W - end.X, ref from, ref to) &&
                    ClipToBoundary(start.W + start.Y, end.W + end.Y, ref from, ref to) &&
                    ClipToBoundary(start.W - start.Y, end.W - end.Y, ref from, ref to))
                {
                    drawing.DrawLine(pen, Project(start, end, from), Project(start, end, to));
                }
            }
        }

        private static bool ClipToBoundary(double start, double end, ref double from, ref double to)
        {
            if (start < 0 && end < 0)
                return false;

            if (start < 0)
                from = Math.Max(from, start / (start - end));
            else if (end < 0)
                to = Math.Min(to, start / (start - end));

            return from <= to;
        }

        private Point Project(Point4D start, Point4D end, double position)
        {
            double w = start.W + (end.W - start.W) * position;
            double x = start.X + (end.X - start.X) * position;
            double y = start.Y + (end.Y - start.Y) * position;
            return new Point((1 + x / w) * RenderSize.Width / 2, (1 - y / w) * RenderSize.Height / 2);
        }
    }
}
