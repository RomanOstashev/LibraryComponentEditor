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
        private bool _basisPointPicking;
        private double[] _basisGridFrame;
        private (Point Screen, bool Snap)? _pointGhostLocation;
        private (Point3D Start, Point3D End)? _rotationAxis;

        internal event Action<Point3D?> WorkPlanePointRequested;
        internal event Action<Point3D?, Vector3D> PortPointRequested;
        internal event Action<Point3D?, Vector3D?> BasisPointRequested;
        internal Func<Guid, RayMeshGeometry3DHitTestResult, bool, (Point3D Origin, Vector3D Normal)?> ResolvePortSurface;
        internal bool IsPickingWorkPlanePoint { get; private set; }

        internal void SetWorkPlanePicking(bool enabled) => SetPointPicking(enabled, preferBody: false);

        internal void SetPortPointPicking()
        {
            SetPointPicking(enabled: true, preferBody: true);
            RefreshPointGhost(Mouse.GetPosition(Viewport.Viewport), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        }

        internal void SetBasisPointPicking(double[] basis)
        {
            SetPointPicking(enabled: true, preferBody: true, basis: true);
            _basisGridFrame = basis;
            if (Viewport.IsMouseOver)
                RefreshPointGhost(Mouse.GetPosition(Viewport.Viewport), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        }

        internal void UpdateBasisPointFrame(double[] basis)
        {
            if (!_basisPointPicking)
                return;
            _basisGridFrame = basis;
            if (_pointGhostLocation.HasValue)
                RefreshPointGhost(_pointGhostLocation.Value.Screen, _pointGhostLocation.Value.Snap);
        }

        private void SetPointPicking(bool enabled, bool preferBody, bool basis = false)
        {
            IsPickingWorkPlanePoint = enabled;
            _preferBodyPoint = enabled && preferBody;
            _basisPointPicking = enabled && basis;
            _basisGridFrame = null;
            ClearPointGhost();
            Viewport.Cursor = enabled ? Cursors.Cross : Cursors.Arrow;
            _snapPoint = null;
            RefreshGuides();
        }

        internal void PickWorkPlaneAt(Point point) => PickWorkPlanePoint(point, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));

        internal void PickWorkPlanePoint(Point point, bool snap)
        {
            if (!IsPickingWorkPlanePoint)
                return;
            if (_basisPointPicking)
            {
                var frame = PickingFrameAt(point, snap);
                BasisPointRequested?.Invoke(frame?.Origin, frame?.Normal);
            }
            else if (_preferBodyPoint)
            {
                var frame = PortFrameAt(point, snap);
                PortPointRequested?.Invoke(frame?.Origin, frame?.Normal ?? new Vector3D(0, 0, 1));
            }
            else
                WorkPlanePointRequested?.Invoke(WorkPlaneHit(point, snap));
        }

        private (Point3D Origin, Vector3D Normal)? PortFrameAt(Point screen, bool snap)
        {
            var frame = PickingFrameAt(screen, snap);
            return frame.HasValue ? (frame.Value.Origin, frame.Value.Normal ?? new Vector3D(0, 0, 1))
                : ((Point3D, Vector3D)?)null;
        }

        // A grid hit has no surface normal. Distinguish it from a horizontal
        // solid face so only the latter overrides the chosen basis directions.
        private (Point3D Origin, Vector3D? Normal)? PickingFrameAt(Point screen, bool snap)
        {
            if (HitBody(screen) is ValueTuple<Guid, RayMeshGeometry3DHitTestResult> hit)
            {
                var frame = ResolvePortSurface?.Invoke(hit.Item1, hit.Item2, snap);
                return frame.HasValue ? (frame.Value.Origin, (Vector3D?)frame.Value.Normal)
                    : ((Point3D, Vector3D?)?)null;
            }
            var position = WorkPlaneHit(screen, snap);
            return position.HasValue ? (position.Value, (Vector3D?)null) : ((Point3D, Vector3D?)?)null;
        }

        private void RefreshPointGhost(Point screen, bool snap)
        {
            _pointGhostLocation = (screen, snap);
            if (_basisPointPicking)
            {
                var frame = PickingFrameAt(screen, snap);
                ShowBasisGhost(frame.HasValue ? BasisPointFrameValues(frame.Value.Origin, frame.Value.Normal, _basisGridFrame) : null);
            }
            else
            {
                var frame = PortFrameAt(screen, snap);
                ShowPortGhost(frame?.Origin, frame?.Normal);
            }
        }

        private void ClearPointGhost()
        {
            _pointGhostLocation = null;
            ShowPortGhost(null, null);
            ShowBasisGhost(null);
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

        private void ShowWorkPlaneSnap(object sender, MouseEventArgs args)
        {
            bool navigating = args.RightButton == MouseButtonState.Pressed || args.MiddleButton == MouseButtonState.Pressed;
            var screen = args.GetPosition(Viewport.Viewport);
            UpdateVisibilityHover(screen, navigating);
            bool snap = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (_preferBodyPoint)
            {
                if (navigating)
                    ClearPointGhost();
                else
                    RefreshPointGhost(screen, snap);
                return;
            }
            UpdateSnapMarker(screen, snap && !navigating);
        }

        internal void UpdateSnapModifier(bool shift)
        {
            var point = Mouse.GetPosition(Viewport.Viewport);
            if (_preferBodyPoint)
            {
                if (Viewport.IsMouseOver)
                    RefreshPointGhost(point, shift);
            }
            else
                UpdateSnapMarker(point, shift && Viewport.IsMouseOver);
        }

        internal void UpdateSnapMarker(Point screen, bool snap)
        {
            _snapPoint = IsPickingWorkPlanePoint && !_preferBodyPoint && snap ? WorkPlaneHit(screen, true) : null;
            RefreshGuides();
        }

        private void ClearWorkPlaneSnap(object sender, MouseEventArgs args)
        {
            ClearGuideHover();
            if (_preferBodyPoint)
                ClearPointGhost();
            else
                UpdateSnapMarker(default, false);
        }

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
            RefreshOperandOutline(projection);
            RefreshPortGuide(projection);
            RefreshBasisGuides(projection);
            RefreshScalePointGuides(projection);
            RefreshBodyBounds(projection);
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
