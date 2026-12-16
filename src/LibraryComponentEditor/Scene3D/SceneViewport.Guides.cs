using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private Point3D? _snapPoint;
        private (Point3D Start, Point3D End)? _rotationAxis;

        internal void PickWorkPlaneAt(Point point) => PickWorkPlanePoint(point, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));

        internal void PickWorkPlanePoint(Point point, bool snap)
        {
            if (IsPickingWorkPlanePoint)
                WorkPlanePointRequested?.Invoke(WorkPlaneHit(point, snap));
        }

        private Point3D? WorkPlaneHit(Point screen, bool snap)
        {
            var projection = GetGuideProjection();
            if (projection == null || !projection.TryPickWorkPlane(screen, out var hit))
                return null;
            if (!snap)
                return hit;

            double step = WorkPlaneGrid.MinorSpacing;
            return new Point3D(Math.Round(hit.X / step, MidpointRounding.AwayFromZero) * step,
                Math.Round(hit.Y / step, MidpointRounding.AwayFromZero) * step, hit.Z);
        }

        private void ShowWorkPlaneSnap(object sender, MouseEventArgs args) =>
            UpdateSnapMarker(args.GetPosition(Viewport.Viewport),
                Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)
                && args.RightButton != MouseButtonState.Pressed && args.MiddleButton != MouseButtonState.Pressed);

        internal void UpdateSnapModifier(bool shift) =>
            UpdateSnapMarker(Mouse.GetPosition(Viewport.Viewport), shift && Viewport.IsMouseOver);

        internal void UpdateSnapMarker(Point screen, bool snap)
        {
            _snapPoint = IsPickingWorkPlanePoint && snap ? WorkPlaneHit(screen, true) : null;
            RefreshGuides();
        }

        private void ClearWorkPlaneSnap(object sender, MouseEventArgs args) => UpdateSnapMarker(default, false);

        internal void ShowRotationAxis(double[] values)
        {
            _rotationAxis = null;
            if (values != null)
            {
                var origin = new Point3D(values[0], values[1], values[2]);
                var direction = new Vector3D(values[3], values[4], values[5]);
                direction.Normalize();
                if (!double.IsNaN(direction.X))
                {
                    const double reach = 100000;
                    _rotationAxis = (origin - reach * direction, origin + reach * direction);
                }
            }
            RefreshGuides();
        }

        private ViewportProjection GetGuideProjection()
        {
            var size = Viewport.Viewport?.RenderSize ?? default;
            return Viewport.Camera is ProjectionCamera camera && size.Width > 0 && size.Height > 0
                ? new ViewportProjection(camera, size) : null;
        }

        private void RefreshGuides()
        {
            var projection = GetGuideProjection();
            if (projection != null && _snapPoint is Point3D snap && projection.TryProjectLine(snap, snap, out var point, out _))
            {
                Canvas.SetLeft(SnapMarker, point.X - SnapMarker.Width / 2);
                Canvas.SetTop(SnapMarker, point.Y - SnapMarker.Height / 2);
                SnapMarker.Visibility = Visibility.Visible;
            }
            else
                SnapMarker.Visibility = Visibility.Collapsed;

            if (projection != null && _rotationAxis is ValueTuple<Point3D, Point3D> axis
                && projection.TryProjectLine(axis.Item1, axis.Item2, out var start, out var end))
            {
                RotationGuide.X1 = start.X;
                RotationGuide.Y1 = start.Y;
                RotationGuide.X2 = end.X;
                RotationGuide.Y2 = end.Y;
                RotationGuide.Visibility = Visibility.Visible;
            }
            else
                RotationGuide.Visibility = Visibility.Collapsed;
        }
    }
}
