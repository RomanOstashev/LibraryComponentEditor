using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private readonly Dictionary<Model3D, (Guid Id, Point3DCollection Edges)> _bodyIds = new Dictionary<Model3D, (Guid, Point3DCollection)>();
        private Guid? _selectedBody;

        internal event Action<Guid?> SelectionRequested;
        internal event Action<Point3D?> WorkPlanePointRequested;
        internal bool IsPickingWorkPlanePoint { get; private set; }

        internal void SetWorkPlanePicking(bool enabled)
        {
            IsPickingWorkPlanePoint = enabled;
            Viewport.Cursor = enabled ? Cursors.Cross : Cursors.Arrow;
            GridSnap.IsEnabled = enabled;
            GridLines.ShowSnapPoint(null);
        }
        private bool HasVisibleGeometry => _bodyIds.Count != 0 || DraftGeometry.Content != null;

        internal void ShowDraft(PrimitivePreview preview)
        {
            GeometryModel3D model = null;
            if (preview != null)
            {
                model = new GeometryModel3D(preview.Mesh, _draftMaterial);
                model.Freeze();
            }
            DraftGeometry.Content = model;
            DraftEdges.Points = preview?.Edges ?? new Point3DCollection();
            UpdateFitModelAvailability();
        }

        internal void ShowAccepted(IEnumerable<KeyValuePair<Guid, PrimitivePreview>> solids)
        {
            var group = new Model3DGroup();
            _bodyIds.Clear();
            foreach (var solid in solids)
            {
                if (solid.Value == null)
                    continue;
                var model = new GeometryModel3D(solid.Value.Mesh, _solidMaterial);
                group.Children.Add(model);
                _bodyIds.Add(model, (solid.Key, solid.Value.Edges));
            }

            group.Freeze();
            AcceptedGeometry.Content = group;
            UpdateFitModelAvailability();
            UpdateAcceptedEdges();
        }

        internal void SelectBody(Guid? id)
        {
            if (_selectedBody == id)
                return;
            _selectedBody = id;
            UpdateAcceptedEdges();
        }

        private void UpdateAcceptedEdges()
        {
            var regularEdges = new Point3DCollection();
            var selectedEdges = new Point3DCollection();
            foreach (var body in _bodyIds.Values)
            {
                var target = body.Id == _selectedBody ? selectedEdges : regularEdges;
                foreach (var point in body.Edges)
                    target.Add(point);
            }
            regularEdges.Freeze();
            selectedEdges.Freeze();
            AcceptedEdges.Points = regularEdges;
            SelectedEdges.Points = selectedEdges;
        }

        private void SelectFromScene(object sender, MouseButtonEventArgs args)
        {
            var point = args.GetPosition(Viewport.Viewport);
            if (IsPickingWorkPlanePoint)
            {
                args.Handled = true;
                PickWorkPlaneAt(point);
            }
            else
                SelectAt(point);
        }

        internal void PickWorkPlaneAt(Point point)
        {
            if (!IsPickingWorkPlanePoint)
                return;
            WorkPlanePointRequested?.Invoke(WorkPlaneHit(point));
        }

        private Point3D? WorkPlaneHit(Point screen)
        {
            var size = Viewport.Viewport.RenderSize;
            if (!(Viewport.Camera is ProjectionCamera camera) || size.Width <= 0 || size.Height <= 0
                || !new ViewportProjection(camera, size).TryPickWorkPlane(screen, out var hit))
                return null;
            return GridSnap.IsChecked == true ? SnapWorkPlanePoint(hit) : hit;
        }

        internal static Point3D SnapWorkPlanePoint(Point3D point)
        {
            double step = WorkPlaneGrid.MinorSpacing;
            return new Point3D(Math.Round(point.X / step, MidpointRounding.AwayFromZero) * step,
                Math.Round(point.Y / step, MidpointRounding.AwayFromZero) * step, point.Z);
        }

        private void ShowWorkPlaneSnap(object sender, MouseEventArgs args)
        {
            bool hovering = IsPickingWorkPlanePoint && GridSnap.IsChecked == true
                && args.RightButton != MouseButtonState.Pressed && args.MiddleButton != MouseButtonState.Pressed;
            GridLines.ShowSnapPoint(hovering ? WorkPlaneHit(args.GetPosition(Viewport.Viewport)) : null);
        }

        private void ClearWorkPlaneSnap(object sender, MouseEventArgs args) => GridLines.ShowSnapPoint(null);
        private void GridSnapChanged(object sender, RoutedEventArgs args) => GridLines.ShowSnapPoint(null);

        internal void SelectAt(Point point)
        {
            var hits = Viewport.Viewport.FindHits(point);
            if (hits != null)
            {
                foreach (var hit in hits)
                {
                    // A preview remains owned by the active draft and never selects a body behind it.
                    if (ReferenceEquals(hit.RayHit.ModelHit, DraftGeometry.Content))
                        return;
                    if (_bodyIds.TryGetValue(hit.RayHit.ModelHit, out var body))
                    {
                        SelectionRequested?.Invoke(body.Id);
                        return;
                    }
                }
            }
            SelectionRequested?.Invoke(null);
        }

        private Rect3D VisibleBounds()
        {
            var bounds = AcceptedGeometry.Content?.Bounds ?? Rect3D.Empty;
            if (DraftGeometry.Content != null)
                bounds.Union(DraftGeometry.Content.Bounds);
            return bounds;
        }

        private static DiffuseMaterial CreateMaterial(Color color, double opacity)
        {
            var material = new DiffuseMaterial(new SolidColorBrush(color) { Opacity = opacity });
            material.Freeze();
            return material;
        }
    }
}
