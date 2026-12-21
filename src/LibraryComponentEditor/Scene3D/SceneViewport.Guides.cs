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
        private bool _preferBodyPoint;
        private (Point3D Start, Point3D End)? _rotationAxis;

        internal event Action<Point3D?> WorkPlanePointRequested;
        internal event Action<Guid?, Point3D?> PortFaceRequested;
        internal bool IsPickingPortFace { get; private set; }

        internal void SetPortFacePicking()
        {
            SetPointPicking(enabled: true, preferBody: true);
            IsPickingPortFace = true;
        }
        internal bool IsPickingWorkPlanePoint { get; private set; }

        internal void SetWorkPlanePicking(bool enabled) => SetPointPicking(enabled, preferBody: false);

        internal void SetPortPointPicking() => SetPointPicking(enabled: true, preferBody: true);

        private void SetPointPicking(bool enabled, bool preferBody)
        {
            IsPickingWorkPlanePoint = enabled;
            _preferBodyPoint = preferBody;
            IsPickingPortFace = false;
            Viewport.Cursor = enabled ? Cursors.Cross : Cursors.Arrow;
            _snapPoint = null;
            RefreshGuides();
        }

        internal void PickWorkPlaneAt(Point point) => PickWorkPlanePoint(point, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));

        internal void PickWorkPlanePoint(Point point, bool snap)
        {
            if (IsPickingPortFace)
            {
                var hit = HitBody(point);
                PortFaceRequested?.Invoke(hit?.Id, hit?.Point);
            }
            else if (IsPickingWorkPlanePoint)
                WorkPlanePointRequested?.Invoke(PlacementHit(point, snap));
        }

        private Point3D? PlacementHit(Point screen, bool snap) =>
            (_preferBodyPoint ? HitBodyPoint(screen) : null) ?? WorkPlaneHit(screen, snap);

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
            _snapPoint = IsPickingWorkPlanePoint && !IsPickingPortFace && snap ? PlacementHit(screen, true) : null;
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
                _rotationAxis = ClipRotationAxis(origin, direction);
            }
            RefreshGuides();
        }

        internal static (Point3D Start, Point3D End)? ClipRotationAxis(Point3D origin, Vector3D direction)
        {
            direction.Normalize();
            if (double.IsNaN(direction.X))
                return null;

            double first = double.NegativeInfinity;
            double last = double.PositiveInfinity;
            if (!ClipAxisCoordinate(origin.X, direction.X, ref first, ref last)
                || !ClipAxisCoordinate(origin.Y, direction.Y, ref first, ref last)
                || !ClipAxisCoordinate(origin.Z, direction.Z, ref first, ref last))
                return null;

            return (origin + first * direction, origin + last * direction);
        }

        private static bool ClipAxisCoordinate(double origin, double direction, ref double first, ref double last)
        {
            const double bound = WorkPlaneGrid.HalfSize;
            if (direction == 0)
                return Math.Abs(origin) <= bound;

            double a = (-bound - origin) / direction;
            double b = (bound - origin) / direction;
            first = Math.Max(first, Math.Min(a, b));
            last = Math.Min(last, Math.Max(a, b));
            return first < last;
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
            RefreshPortGuide(projection);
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
