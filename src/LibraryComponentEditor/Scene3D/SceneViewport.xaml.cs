using System;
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

        public SceneViewport()
        {
            InitializeComponent();
            // Helix may mark camera mouse input handled; visibility still needs the release to distinguish a click from a drag.
            Viewport.AddHandler(PreviewMouseRightButtonDownEvent, new MouseButtonEventHandler(BeginVisibilityClick), true);
            Viewport.AddHandler(PreviewMouseRightButtonUpEvent, new MouseButtonEventHandler(EndVisibilityClick), true);
            Viewport.AddHandler(Mouse.LostMouseCaptureEvent, new MouseEventHandler(VisibilityCaptureLost), true);
            Unloaded += (sender, args) => VisibilityGestureEnded?.Invoke();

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

            var frame = ViewportFraming.Fit(VisibleBounds(), camera.LookDirection, camera.FieldOfView,
                camera.NearPlaneDistance, Viewport.Viewport.ActualWidth, Viewport.Viewport.ActualHeight);
            if (!frame.HasValue)
                return;

            Viewport.CameraController.PushCameraSetting();
            camera.FarPlaneDistance = Math.Max(camera.FarPlaneDistance, frame.Value.FarPlane);
            camera.Position = frame.Value.Position;
            camera.LookDirection = frame.Value.LookDirection;
        }
    }
}
