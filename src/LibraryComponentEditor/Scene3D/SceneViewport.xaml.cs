using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport : UserControl
    {
        private readonly DiffuseMaterial _solidMaterial;
        private readonly DiffuseMaterial _draftMaterial;

        public SceneViewport()
        {
            InitializeComponent();

            var solidColor = (Color)FindResource("SceneSolidColor");
            _solidMaterial = CreateMaterial(solidColor, 1);
            _draftMaterial = CreateMaterial(solidColor, 0.5);
            FillLight.Direction = -KeyLight.Direction;

            GridLines.SetLineColor((Color)FindResource("SceneGridColor"));
            GridLines.Refresh(Viewport.Camera);
            Viewport.CameraChanged += (sender, args) =>
            {
                GridLines.Refresh(Viewport.Camera);
                RefreshGuides();
            };
            SizeChanged += (sender, args) => RefreshGuides();
        }

        private void UpdateFitModelAvailability() => FitModelButton.IsEnabled = HasVisibleGeometry;

        private void FitView(object sender, RoutedEventArgs args)
        {
            if (!HasVisibleGeometry || !(Viewport.Camera is PerspectiveCamera camera)
                || Viewport.Viewport.ActualWidth <= 0 || Viewport.Viewport.ActualHeight <= 0)
                return;

            var bounds = VisibleBounds();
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
    }
}
