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
        private readonly Dictionary<Model3D, Guid> _bodyIds = new Dictionary<Model3D, Guid>();
        private readonly Dictionary<Guid, PrimitivePreview> _acceptedBodyPreviews = new Dictionary<Guid, PrimitivePreview>();
        private readonly HashSet<Guid> _selectedBodies = new HashSet<Guid>();
        internal bool AdditiveSelection { get; private set; }

        internal event Action<Guid?> SelectionRequested;
        internal event Action DraftSelectionToggled;
        // Returns true when a modeling draft owns this click (even if validation failed).
        internal Func<bool> ConfirmDraftClick { get; set; }
        internal void FocusModelingSurface() => Viewport.Focus();

        private bool HasVisibleGeometry => _bodyIds.Count != 0 || DraftGeometry.Content != null || !_operandSelectionBounds.IsEmpty || !_localBasisBounds.IsEmpty;

        internal void ShowDraft(PrimitivePreview preview)
        {
            GeometryModel3D model = null;
            if (preview != null && !preview.IsEmpty)
            {
                model = new GeometryModel3D(preview.Mesh, _draftMaterial);
                model.Freeze();
            }
            DraftGeometry.Content = model;
            // A selected editable solid is replaced by its draft model. Use the same
            // highlighted guide as the accepted selection, including smooth bodies.
            DraftEdges.Points = preview?.SelectionEdges ?? new Point3DCollection();
            UpdateFitModelAvailability();
        }

        internal PrimitivePreview AcceptedBodyPreview(Guid id) =>
            _acceptedBodyPreviews.TryGetValue(id, out var preview) ? preview : null;

        internal void ShowAccepted(IEnumerable<KeyValuePair<Guid, PrimitivePreview>> solids)
        {
            var group = new Model3DGroup();
            _bodyIds.Clear();
            _acceptedBodyPreviews.Clear();
            foreach (var solid in solids)
            {
                if (solid.Value == null || solid.Value.IsEmpty)
                    continue;
                var model = new GeometryModel3D(solid.Value.Mesh, _solidMaterial);
                group.Children.Add(model);
                _bodyIds.Add(model, solid.Key);
                _acceptedBodyPreviews.Add(solid.Key, solid.Value);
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
            foreach (var body in _acceptedBodyPreviews)
            {
                bool selected = _selectedBodies.Contains(body.Key);
                var target = selected ? selectedEdges : regularEdges;
                foreach (var point in selected ? body.Value.SelectionEdges : body.Value.Edges)
                    target.Add(point);
            }
            regularEdges.Freeze();
            selectedEdges.Freeze();
            AcceptedEdges.Points = regularEdges;
            SelectedEdges.Points = selectedEdges;
        }

        private void SelectFromScene(object sender, MouseButtonEventArgs args)
        {
            // Do not turn a simultaneous camera-control gesture into a modeling click.
            if (Mouse.RightButton == MouseButtonState.Pressed || Mouse.MiddleButton == MouseButtonState.Pressed)
                return;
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
                try
                {
                    if (SelectAt(point))
                        args.Handled = true;
                }
                finally { AdditiveSelection = false; }
            }
        }

        internal bool SelectAt(Point point)
        {
            // Confirm before hit testing: the result might be empty, hidden, or outside this pixel.
            // Ctrl/modified selection and camera/navigation input do not confirm a construction.
            if (!AdditiveSelection && Keyboard.Modifiers == ModifierKeys.None &&
                Mouse.RightButton == MouseButtonState.Released && Mouse.MiddleButton == MouseButtonState.Released &&
                ConfirmDraftClick?.Invoke() == true)
                return true;

            var (basis, port) = HitSceneGuide(point);
            if (port != null && PortSelectionRequested != null)
            {
                PortSelectionRequested(port);
                return false;
            }
            if (basis.HasValue)
            {
                SelectionRequested?.Invoke(basis.Value);
                return false;
            }

            foreach (var hit in SceneBodyHits(point))
            {
                // A preview remains owned by the active draft and never selects a body behind it.
                if (hit.Id.HasValue)
                    SelectionRequested?.Invoke(hit.Id.Value);
                else if (AdditiveSelection)
                    DraftSelectionToggled?.Invoke();
                return false;
            }
            SelectionRequested?.Invoke(null);
            return false;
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
                    yield return (body, hit.RayHit);
            }
        }

        private Rect3D VisibleBounds()
        {
            var bounds = AcceptedGeometry.Content?.Bounds ?? Rect3D.Empty;
            if (DraftGeometry.Content != null)
                bounds.Union(DraftGeometry.Content.Bounds);
            bounds.Union(_operandSelectionBounds);
            // Persistently visible auxiliary guides must not zoom the model
            // out. If only coordinate systems exist, fit their axes instead.
            return bounds.IsEmpty ? _localBasisBounds : bounds;
        }

        private static DiffuseMaterial CreateMaterial(Color color, double opacity)
        {
            var material = new DiffuseMaterial(new SolidColorBrush(color) { Opacity = opacity });
            material.Freeze();
            return material;
        }
    }
}
