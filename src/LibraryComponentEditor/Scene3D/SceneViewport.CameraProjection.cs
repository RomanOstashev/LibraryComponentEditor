using System;
using System.ComponentModel;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private static readonly DependencyPropertyDescriptor ProjectionModeDescriptor =
            DependencyPropertyDescriptor.FromProperty(HelixViewport3D.OrthographicProperty, typeof(HelixViewport3D));
        private ProjectionCamera _observedCamera;
        private bool _observedOrthographic;
        private bool _observingProjection;
        private bool _synchronizingProjection;

        private void InitializeCameraProjection()
        {
            Viewport.Loaded += (sender, args) => ObserveProjectionMode();
            Viewport.Unloaded += (sender, args) => StopObservingProjectionMode();
            Viewport.CameraChanged += (sender, args) =>
            {
                // Helix copies the old pose to the new camera one property at
                // a time. Never project guides from that intermediate pose.
                if (_synchronizingProjection || _observingProjection && _observedOrthographic != Viewport.Orthographic)
                    return;
                _observedCamera = Viewport.Camera;
                RefreshCameraPresentation();
            };
            RefreshCameraPresentation();
        }

        private void ObserveProjectionMode()
        {
            if (_observingProjection)
                return;
            _observedCamera = Viewport.Camera;
            _observedOrthographic = Viewport.Orthographic;
            ProjectionModeDescriptor.AddValueChanged(Viewport, ProjectionModeChanged);
            _observingProjection = true;
            RefreshCameraPresentation();
        }

        private void StopObservingProjectionMode()
        {
            if (!_observingProjection)
                return;
            ProjectionModeDescriptor.RemoveValueChanged(Viewport, ProjectionModeChanged);
            _observingProjection = false;
            _observedCamera = null;
        }

        private void ProjectionModeChanged(object sender, EventArgs args)
        {
            var previous = _observedCamera;
            var current = Viewport.Camera;
            _observedCamera = current;
            _observedOrthographic = Viewport.Orthographic;
            _synchronizingProjection = true;
            try
            {
                // Helix's Orthographic toggle copies pose/framing but explicitly
                // leaves near/far at the destination camera's previous values.
                // Fit may have expanded the visible range on the old camera.
                if (previous != null && current != null && !ReferenceEquals(previous, current))
                {
                    // Expand first if needed so the clipping interval stays valid
                    // even when a restored camera has a much larger near plane.
                    if (current.FarPlaneDistance <= previous.NearPlaneDistance)
                        current.FarPlaneDistance = previous.FarPlaneDistance;
                    current.NearPlaneDistance = previous.NearPlaneDistance;
                    current.FarPlaneDistance = previous.FarPlaneDistance;
                }
            }
            finally
            {
                _synchronizingProjection = false;
            }
            // Camera replacement alone does not raise Helix CameraChanged when
            // every copied camera property already has the destination value.
            RefreshCameraPresentation();
        }

        private void RefreshCameraPresentation()
        {
            GridLines.Refresh(Viewport.Camera);
            RefreshGuides();
            RefreshLineDepthOffsets();
        }

        private void RefreshLineDepthOffsets()
        {
            double width = Viewport.Viewport.ActualWidth;
            if (width <= 0)
                return;

            var camera = Viewport.Camera;
            double edgeBias = PixelDepthOffset(camera, width, AcceptedEdges.Thickness);
            SetDepthOffset(edgeBias, AcceptedEdges, SelectedEdges, DraftEdges);

            double worldAxisBias = PixelDepthOffset(camera, width, AxisX.Thickness);
            SetDepthOffset(worldAxisBias, AxisX, AxisY, AxisZ);

            double basisBias = PixelDepthOffset(camera, width, LocalBasisX.Thickness);
            SetDepthOffset(basisBias, LocalBasisX, LocalBasisY, LocalBasisZ, BasisGhostX, BasisGhostY, BasisGhostZ);
            // Keep the selection outline just behind the colored axes.
            LocalBasisOutline.DepthOffset = basisBias * 0.9;
        }

        private static void SetDepthOffset(double bias, params LinesVisual3D[] lines)
        {
            foreach (var line in lines)
                line.DepthOffset = bias;
        }

        private static double PixelDepthOffset(ProjectionCamera camera, double width, double thickness)
        {
            // Helix 2.27.3 subtracts DepthOffset from homogeneous screen Z.
            // Under orthographic projection a constant 0.01 moves geometry by
            // 1% of the entire near/far range, often outside the near plane.
            // Use approximately one stroke width in world depth instead.
            double bias;
            if (camera is PerspectiveCamera perspective)
            {
                bias = 2 * perspective.NearPlaneDistance * Math.Tan(perspective.FieldOfView * Math.PI / 360)
                    * thickness / width;
            }
            else if (camera is OrthographicCamera orthographic)
            {
                // Match CameraHelper.GetProjectionMatrix's finite fallback.
                double far = double.IsPositiveInfinity(orthographic.FarPlaneDistance)
                    ? orthographic.NearPlaneDistance * 1e5 : orthographic.FarPlaneDistance;
                bias = orthographic.Width * thickness / width / (far - orthographic.NearPlaneDistance);
            }
            else return 0;

            return NumericValue.IsFinite(bias) && bias > 0 ? bias : 0;
        }
    }
}
