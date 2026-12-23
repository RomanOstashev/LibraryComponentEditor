using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace LibraryComponentEditor.UI
{
    internal static class ContextCommandMenu
    {
        internal static ContextMenu AtMouse(FrameworkElement owner)
        {
            var menu = new ContextMenu
            {
                PlacementTarget = owner,
                Placement = PlacementMode.MousePoint,
                Style = (Style)owner.FindResource("LceContextMenu")
            };
            // A popup lives in its own visual tree. Carry the host palette across its boundary.
            foreach (string key in new[] { "WindowBackground", "ControlBorder", "Glyph", "SelectedItemBackground", "DisabledForeground" })
            {
                string resource = "Renga.WPF.Styles.Brush." + key;
                menu.Resources[resource] = owner.FindResource(resource);
            }

            return menu;
        }
    }
}
