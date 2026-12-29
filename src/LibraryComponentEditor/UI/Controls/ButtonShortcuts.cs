using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LibraryComponentEditor.UI
{
    // One binding supplies both the caption and the real button command. WPF KeyGesture
    // does not support Shift-only letter gestures, so route these in PreviewKeyDown.
    internal sealed class ButtonShortcuts
    {
        private readonly Dictionary<(Key Key, ModifierKeys Modifiers), Button> _buttons =
            new Dictionary<(Key, ModifierKeys), Button>();
        private readonly Dictionary<Button, string> _labels = new Dictionary<Button, string>();

        internal void Register(Button button, Key key, ModifierKeys modifiers)
        {
            _buttons.Add((key, modifiers), button);
            _labels.Add(button, Format(key, modifiers));
            SetCaption(button, (string)button.ToolTip);
            ToolTipService.SetShowOnDisabled(button, true);
        }

        internal void SetCaption(Button button, string caption)
        {
            button.ToolTip = _labels.TryGetValue(button, out var shortcut)
                ? caption + " (" + shortcut + ")" : caption;
        }

        internal bool TryExecute(Key key, ModifierKeys modifiers, bool repeat)
        {
            if (!_buttons.TryGetValue((key, modifiers), out var button))
                return false;
            if (!repeat && button.IsEnabled && button.IsVisible)
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
            // Consume recognized gestures when unavailable too; they must never trigger a
            // different command in Helix or access-key handling.
            return true;
        }

        private static string Format(Key key, ModifierKeys modifiers)
        {
            return (modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") +
                (modifiers.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") +
                (modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + key;
        }
    }
}
