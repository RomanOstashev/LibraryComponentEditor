using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private Point? _visibilityClickStart;
        private bool _visibilityDragged;
        internal Func<Guid?, string, (bool CanShow, bool CanHide)> VisibilityAvailability { get; set; }
        internal event Action<Guid?, string, bool> VisibilityRequested;

        private void BeginVisibilityClick(object sender, MouseButtonEventArgs args)
        {
            Viewport.ToolTip = null;
            _visibilityClickStart = args.GetPosition(Viewport.Viewport);
            _visibilityDragged = false;
        }

        private void UpdateVisibilityHover(Point screen, bool navigating)
        {
            if (_visibilityClickStart.HasValue && navigating)
                _visibilityDragged |= IsDrag(screen);
            string port = navigating || IsPickingWorkPlanePoint ? null : HitPortMarker(screen);
            if (!Equals(Viewport.ToolTip, port))
                Viewport.ToolTip = port;
        }

        private bool IsDrag(Point screen)
        {
            var delta = screen - _visibilityClickStart.GetValueOrDefault();
            return Math.Abs(delta.X) > SystemParameters.MinimumHorizontalDragDistance
                || Math.Abs(delta.Y) > SystemParameters.MinimumVerticalDragDistance;
        }

        private void EndVisibilityClick(object sender, MouseButtonEventArgs args)
        {
            var point = args.GetPosition(Viewport.Viewport);
            bool click = _visibilityClickStart.HasValue && !_visibilityDragged && !IsDrag(point);
            _visibilityClickStart = null;
            if (!click || IsPickingWorkPlanePoint || VisibilityAvailability == null)
                return;

            // Open after Helix has handled the mouse release; dragging still rotates the camera.
            string port = HitPortMarker(point);
            Guid? body = port == null ? SceneBodyHits(point).FirstOrDefault().Id : null;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => ShowVisibilityMenu(body, port)));
        }

        private void ShowVisibilityMenu(Guid? body, string port)
        {
            if (!IsLoaded || VisibilityAvailability == null)
                return;
            var (canShow, canHide) = VisibilityAvailability(body, port);
            var menu = new ContextMenu { PlacementTarget = Viewport, Placement = PlacementMode.MousePoint };
            var show = new MenuItem { Header = "Показать", InputGestureText = "Ctrl+Shift+H", IsEnabled = canShow };
            var hide = new MenuItem { Header = "Скрыть", InputGestureText = "Ctrl+H", IsEnabled = canHide };
            show.Click += (sender, args) => VisibilityRequested?.Invoke(body, port, true);
            hide.Click += (sender, args) => VisibilityRequested?.Invoke(body, port, false);
            menu.Items.Add(show);
            menu.Items.Add(hide);
            menu.IsOpen = true;
        }
    }
}
