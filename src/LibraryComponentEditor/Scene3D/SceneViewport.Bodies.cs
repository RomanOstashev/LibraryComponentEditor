using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private readonly Dictionary<Model3D, Guid> _bodyIds = new Dictionary<Model3D, Guid>();
        private Guid? _selectedBody;

        internal event Action<Guid?> SelectionRequested;
        private bool HasVisibleGeometry => _bodyIds.Count != 0 || DraftGeometry.Content != null;

        internal void ShowDraft(MeshGeometry3D preview)
        {
            var edges = new Point3DCollection();
            GeometryModel3D model = null;
            if (preview != null)
            {
                AddBoxEdges(edges, preview.Bounds);
                model = new GeometryModel3D(preview, _draftMaterial);
                model.Freeze();
            }
            edges.Freeze();
            DraftGeometry.Content = model;
            DraftEdges.Points = edges;
            UpdateFitModelAvailability();
        }

        internal void ShowAccepted(IEnumerable<KeyValuePair<Guid, MeshGeometry3D>> solids)
        {
            var group = new Model3DGroup();
            _bodyIds.Clear();
            foreach (var solid in solids)
            {
                if (solid.Value == null)
                    continue;
                var model = new GeometryModel3D(solid.Value, _solidMaterial);
                group.Children.Add(model);
                _bodyIds.Add(model, solid.Key);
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
            foreach (var body in _bodyIds)
                AddBoxEdges(body.Value == _selectedBody ? selectedEdges : regularEdges, body.Key.Bounds);
            regularEdges.Freeze();
            selectedEdges.Freeze();
            AcceptedEdges.Points = regularEdges;
            SelectedEdges.Points = selectedEdges;
        }

        private void SelectFromScene(object sender, MouseButtonEventArgs args) =>
            SelectAt(args.GetPosition(Viewport.Viewport));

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
                    if (_bodyIds.TryGetValue(hit.RayHit.ModelHit, out Guid id))
                    {
                        SelectionRequested?.Invoke(id);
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

        private static void AddBoxEdges(Point3DCollection edges, Rect3D bounds)
        {
            var corners = new Point3D[8];
            for (int i = 0; i < corners.Length; i++)
                corners[i] = new Point3D(bounds.X + ((i & 1) != 0 ? bounds.SizeX : 0),
                    bounds.Y + ((i & 2) != 0 ? bounds.SizeY : 0),
                    bounds.Z + ((i & 4) != 0 ? bounds.SizeZ : 0));

            // Adjacent corners differ by one coordinate. Emit each of the 12 edges once.
            for (int axis = 1; axis <= 4; axis <<= 1)
                for (int i = 0; i < corners.Length; i++)
                    if ((i & axis) == 0)
                    {
                        edges.Add(corners[i]);
                        edges.Add(corners[i | axis]);
                    }
        }

        private static DiffuseMaterial CreateMaterial(Color color, double opacity)
        {
            var material = new DiffuseMaterial(new SolidColorBrush(color) { Opacity = opacity });
            material.Freeze();
            return material;
        }
    }
}
