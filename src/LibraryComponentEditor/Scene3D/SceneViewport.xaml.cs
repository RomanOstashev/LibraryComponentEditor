using System;
using System.Linq;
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
            // Drop Helix's local Clipboard command binding, not the shared WPF Copy gestures.
            foreach (var binding in Viewport.CommandBindings.Cast<CommandBinding>()
                .Where(binding => binding.Command == ApplicationCommands.Copy).ToArray())
                Viewport.CommandBindings.Remove(binding);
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
            InitializeCameraProjection();
            SizeChanged += (sender, args) => RefreshGuides();
            Viewport.Viewport.SizeChanged += (sender, args) =>
            {
                // A splitter or opening a card can arrange the inner viewport after the control.
                // Project the outlines using the final viewport size, not the previous layout.
                RefreshGuides();
                RefreshLineDepthOffsets();
            };
        }

        internal bool TryHandleShortcut(Key key, ModifierKeys modifiers, bool repeat)
        {
            if (key == Key.Insert && modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                if (!repeat && Viewport.Viewport.ActualWidth > 0 && Viewport.Viewport.ActualHeight > 0)
                    Viewport.Copy();
                return true;
            }

            // The six former movement keys are disabled by IsMoveEnabled. Consume their
            // unmodified gestures too, while the parent routes actual modeling commands.
            return modifiers == ModifierKeys.None &&
                (key == Key.W || key == Key.A || key == Key.S || key == Key.D || key == Key.Q || key == Key.Z)
                || modifiers == ModifierKeys.Control && (key == Key.C || key == Key.Insert);
        }

        private void UpdateFitModelAvailability() => FitModelButton.IsEnabled = HasVisibleGeometry;

        private void FitView(object sender, RoutedEventArgs args)
        {
            double width = Viewport.Viewport.ActualWidth, height = Viewport.Viewport.ActualHeight;
            if (!HasVisibleGeometry || width <= 0 || height <= 0)
                return;

            var bounds = VisibleBounds();
            if (Viewport.Camera is PerspectiveCamera perspective)
            {
                var frame = ViewportFraming.Fit(bounds, perspective.LookDirection, perspective.FieldOfView,
                    perspective.NearPlaneDistance, width, height);
                if (frame.HasValue)
                    ApplyFrame(perspective, frame.Value.Position, frame.Value.LookDirection, frame.Value.FarPlane);
            }
            else if (Viewport.Camera is OrthographicCamera orthographic)
            {
                var frame = ViewportFraming.FitOrthographic(bounds, orthographic.LookDirection,
                    orthographic.NearPlaneDistance, width, height);
                if (frame.HasValue)
                {
                    ApplyFrame(orthographic, frame.Value.Position, frame.Value.LookDirection, frame.Value.FarPlane);
                    orthographic.Width = frame.Value.Width;
                }
            }
        }

        private void ApplyFrame(ProjectionCamera camera, Point3D position, Vector3D lookDirection, double farPlane)
        {
            Viewport.CameraController.PushCameraSetting();
            camera.FarPlaneDistance = Math.Max(camera.FarPlaneDistance, farPlane);
            camera.Position = position;
            camera.LookDirection = lookDirection;
        }
    }
}
