using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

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

        // All command rows use the same presentation regardless of the owner or
        // action. The caller supplies only the command contents and behaviour.
        internal static void AddCommand(ContextMenu menu, string header, string iconKey,
            bool enabled, Action execute, string shortcut = "")
        {
            var owner = (FrameworkElement)menu.PlacementTarget;
            var item = new MenuItem
            {
                Header = header,
                InputGestureText = shortcut,
                IsEnabled = enabled,
                Style = (Style)owner.FindResource("LceContextCommand"),
                Icon = new Image
                {
                    Source = (ImageSource)owner.FindResource(iconKey),
                    Style = (Style)owner.FindResource("LceContextCommandIcon")
                }
            };
            item.Click += (sender, args) => execute?.Invoke();
            menu.Items.Add(item);
        }
    }
}
