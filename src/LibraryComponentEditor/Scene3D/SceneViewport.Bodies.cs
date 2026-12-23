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
        private readonly HashSet<Guid> _selectedBodies = new HashSet<Guid>();
        internal bool AdditiveSelection { get; private set; }

        internal event Action<Guid?> SelectionRequested;
        internal event Action DraftSelectionToggled;
        internal event Action DraftClicked;

        private bool HasVisibleGeometry => _bodyIds.Count != 0 || DraftGeometry.Content != null || !_operandSelectionBounds.IsEmpty;

        internal void ShowDraft(PrimitivePreview preview)
        {
            GeometryModel3D model = null;
            if (preview != null && !preview.IsEmpty)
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
                if (solid.Value == null || solid.Value.IsEmpty)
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

        internal void ClearBodySelection()
        {
            SelectBodies(Array.Empty<Guid>());
            ShowOperandSelection(Array.Empty<PrimitivePreview>());
        }

        internal void SelectBodies(IEnumerable<Guid> ids)
        {
            var next = new HashSet<Guid>(ids);
            if (_selectedBodies.SetEquals(next))
                return;
            _selectedBodies.Clear();
            _selectedBodies.UnionWith(next);
            UpdateAcceptedEdges();
        }

        private void UpdateAcceptedEdges()
        {
            var regularEdges = new Point3DCollection();
            var selectedEdges = new Point3DCollection();
            foreach (var body in _bodyIds.Values)
            {
                var target = _selectedBodies.Contains(body.Id) ? selectedEdges : regularEdges;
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
            {
                // The next Ctrl+A belongs to the scene, even when Ctrl+click consumes the mouse event.
                Viewport.Focus();
                AdditiveSelection = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                if (AdditiveSelection)
                    args.Handled = true;
                try { SelectAt(point); }
                finally { AdditiveSelection = false; }
            }
        }

        internal void SelectAt(Point point)
        {
            if (HitPortMarker(point) is string port && PortSelectionRequested != null)
            {
                PortSelectionRequested(port);
                return;
            }

            foreach (var hit in SceneBodyHits(point))
            {
                // A preview remains owned by the active draft and never selects a body behind it.
                if (hit.Id.HasValue)
                    SelectionRequested?.Invoke(hit.Id.Value);
                else if (AdditiveSelection)
                    DraftSelectionToggled?.Invoke();
                else
                    DraftClicked?.Invoke();
                return;
            }
            SelectionRequested?.Invoke(null);
        }

        private (Guid Id, RayMeshGeometry3DHitTestResult Hit)? HitBody(Point point)
        {
            foreach (var hit in SceneBodyHits(point))
                if (hit.Id.HasValue)
                    return (hit.Id.Value, hit.Hit);
            return null;
        }

        private IEnumerable<(Guid? Id, RayMeshGeometry3DHitTestResult Hit)> SceneBodyHits(Point point)
        {
            var hits = Viewport.Viewport.FindHits(point);
            if (hits == null)
                yield break;
            foreach (var hit in hits)
            {
                var model = hit.RayHit.ModelHit;
                if (ReferenceEquals(model, DraftGeometry.Content))
                    yield return (null, hit.RayHit);
                else if (_bodyIds.TryGetValue(model, out var body))
                    yield return (body.Id, hit.RayHit);
            }
        }

        private Rect3D VisibleBounds()
        {
            var bounds = AcceptedGeometry.Content?.Bounds ?? Rect3D.Empty;
            if (DraftGeometry.Content != null)
                bounds.Union(DraftGeometry.Content.Bounds);
            bounds.Union(_operandSelectionBounds);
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
