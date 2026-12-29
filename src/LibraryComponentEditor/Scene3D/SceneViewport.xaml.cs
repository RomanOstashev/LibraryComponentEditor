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
