using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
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
            CreateVisibilityMenu(body, port).IsOpen = true;
        }

        private ContextMenu CreateVisibilityMenu(Guid? body, string port)
        {
            var (canShow, canHide) = VisibilityAvailability(body, port);
            var menu = new ContextMenu
            {
                PlacementTarget = Viewport,
                Placement = PlacementMode.MousePoint,
                Style = (Style)FindResource("LceContextMenu")
            };
            // A popup lives in its own visual tree. Carry the host palette across its boundary.
            foreach (string key in new[] { "WindowBackground", "ControlBorder", "Glyph", "SelectedItemBackground", "DisabledForeground" })
            {
                string resource = "Renga.WPF.Styles.Brush." + key;
                menu.Resources[resource] = FindResource(resource);
            }

            menu.Items.Add(CreateVisibilityCommand("Показать", "Ctrl+Shift+H", "VisibleObjectIcon", canShow, body, port, true));
            menu.Items.Add(CreateVisibilityCommand("Скрыть", "Ctrl+H", "HiddenObjectIcon", canHide, body, port, false));
            return menu;
        }

        private MenuItem CreateVisibilityCommand(string header, string shortcut, string icon, bool enabled,
            Guid? body, string port, bool show)
        {
            var item = new MenuItem
            {
                Header = header,
                InputGestureText = shortcut,
                IsEnabled = enabled,
                Style = (Style)FindResource("LceContextCommand"),
                Icon = new Image { Source = (ImageSource)FindResource(icon), Width = 16, Height = 16 }
            };
            item.Click += (sender, args) => VisibilityRequested?.Invoke(body, port, show);
            return item;
        }
    }
}
