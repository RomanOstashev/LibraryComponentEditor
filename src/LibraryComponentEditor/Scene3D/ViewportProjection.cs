using System;
using System.Windows;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace LibraryComponentEditor.Scene3D
{
    internal sealed class ViewportProjection
    {
        private readonly Matrix3D _transform;
        private readonly Size _viewport;

        internal ViewportProjection(ProjectionCamera camera, Size viewport)
        {
            _transform = camera.GetTotalTransform(viewport.Width / viewport.Height);
            _viewport = viewport;
        }

        internal bool TryProjectLine(Point3D start, Point3D end, out Point screenStart, out Point screenEnd)
        {
            var clipStart = ToClipSpace(start);
            var clipEnd = ToClipSpace(end);
            double from = 0;
            double to = 1;

            // Clip before dividing by W so lines crossing the near plane still project correctly.
            if (ClipToBoundary(clipStart.Z, clipEnd.Z, ref from, ref to) &&
                ClipToBoundary(clipStart.W - clipStart.Z, clipEnd.W - clipEnd.Z, ref from, ref to) &&
                ClipToBoundary(clipStart.W + clipStart.X, clipEnd.W + clipEnd.X, ref from, ref to) &&
                ClipToBoundary(clipStart.W - clipStart.X, clipEnd.W - clipEnd.X, ref from, ref to) &&
                ClipToBoundary(clipStart.W + clipStart.Y, clipEnd.W + clipEnd.Y, ref from, ref to) &&
                ClipToBoundary(clipStart.W - clipStart.Y, clipEnd.W - clipEnd.Y, ref from, ref to))
            {
                screenStart = ToScreen(clipStart, clipEnd, from);
                screenEnd = ToScreen(clipStart, clipEnd, to);
                return true;
            }

            screenStart = default;
            screenEnd = default;
            return false;
        }

        private Point4D ToClipSpace(Point3D point)
        {
            return _transform.Transform(new Point4D(point.X, point.Y, point.Z, 1));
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

        private Point ToScreen(Point4D start, Point4D end, double position)
        {
            double w = start.W + (end.W - start.W) * position;
            double x = start.X + (end.X - start.X) * position;
            double y = start.Y + (end.Y - start.Y) * position;
            return new Point((1 + x / w) * _viewport.Width / 2, (1 - y / w) * _viewport.Height / 2);
        }
    }
}
