using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport : UserControl
    {
        private readonly DiffuseMaterial _solidMaterial;
        private readonly DiffuseMaterial _draftMaterial;
        private readonly Dictionary<Model3D, Guid> _bodyIds = new Dictionary<Model3D, Guid>();
        private Guid? _selectedBody;

        internal event Action<Guid?> SelectionRequested;
        private bool HasVisibleGeometry => _bodyIds.Count != 0 || DraftGeometry.Content != null;

        public SceneViewport()
        {
            InitializeComponent();

            var solidColor = (Color)FindResource("SceneSolidColor");
            _solidMaterial = CreateMaterial(solidColor, 1);
            _draftMaterial = CreateMaterial(solidColor, 0.5);
            FillLight.Direction = -KeyLight.Direction;

            GridLines.SetLineColor((Color)FindResource("SceneGridColor"));
            GridLines.Refresh(Viewport.Camera);
            Viewport.CameraChanged += (sender, args) => GridLines.Refresh(Viewport.Camera);
        }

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
            FitModelButton.IsEnabled = HasVisibleGeometry;
        }

        internal void ShowAccepted(IEnumerable<KeyValuePair<Guid, MeshGeometry3D>> solids)
        {
            var group = new Model3DGroup();
            var edges = new Point3DCollection();
            _bodyIds.Clear();
            foreach (var solid in solids)
            {
                if (solid.Value == null)
                    continue;
                var model = new GeometryModel3D(solid.Value, _solidMaterial);
                group.Children.Add(model);
                _bodyIds.Add(model, solid.Key);
                AddBoxEdges(edges, model.Bounds);
            }

            group.Freeze();
            edges.Freeze();
            AcceptedGeometry.Content = group;
            AcceptedEdges.Points = edges;
            FitModelButton.IsEnabled = HasVisibleGeometry;
            HighlightSelection();
        }

        internal void SelectBody(Guid? id)
        {
            if (_selectedBody == id)
                return;
            _selectedBody = id;
            HighlightSelection();
        }

        private void HighlightSelection()
        {
            var edges = new Point3DCollection();
            if (_selectedBody.HasValue)
            {
                foreach (var body in _bodyIds)
                {
                    if (body.Value != _selectedBody.Value)
                        continue;
                    AddBoxEdges(edges, body.Key.Bounds);
                    break;
                }
            }
            edges.Freeze();
            SelectedEdges.Points = edges;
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

        private void FitView(object sender, RoutedEventArgs args)
        {
            if (!HasVisibleGeometry || !(Viewport.Camera is PerspectiveCamera camera)
                || Viewport.Viewport.ActualWidth <= 0 || Viewport.Viewport.ActualHeight <= 0)
                return;

            var bounds = AcceptedGeometry.Content?.Bounds ?? Rect3D.Empty;
            if (DraftGeometry.Content != null)
                bounds.Union(DraftGeometry.Content.Bounds);
            var diagonal = new Vector3D(bounds.SizeX, bounds.SizeY, bounds.SizeZ);
            double radius = diagonal.Length * 0.5;
            var center = bounds.Location + diagonal * 0.5;
            var direction = camera.LookDirection;
            direction.Normalize();

            // WPF's FieldOfView is horizontal. Fit a bounding sphere to the tighter view dimension.
            double horizontalTangent = Math.Tan(camera.FieldOfView * Math.PI / 360);
            double verticalTangent = horizontalTangent * Viewport.Viewport.ActualHeight / Viewport.Viewport.ActualWidth;
            double distance = Math.Max(1.08 * radius / Math.Sin(Math.Atan(Math.Min(horizontalTangent, verticalTangent))),
                radius + 1.08 * camera.NearPlaneDistance);
            double far = distance + 1.08 * radius;
            if (double.IsInfinity(far) || double.IsNaN(far))
                return;

            Viewport.CameraController.PushCameraSetting();
            camera.FarPlaneDistance = Math.Max(camera.FarPlaneDistance, far);
            camera.Position = center - direction * distance;
            camera.LookDirection = direction * distance;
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
