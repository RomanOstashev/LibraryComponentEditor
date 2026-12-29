using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using LibraryComponentEditor.UI;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private readonly ButtonShortcuts _toolbarShortcuts = new ButtonShortcuts();

        private void InitializeWindowShortcuts()
        {
            const ModifierKeys ctrl = ModifierKeys.Control;
            const ModifierKeys ctrlShift = ctrl | ModifierKeys.Shift;
            _toolbarShortcuts.Register(UndoModelingButton, Key.Z, ctrl);
            _toolbarShortcuts.Register(RedoModelingButton, Key.Z, ctrlShift);
            _toolbarShortcuts.Register(NewStyleButton, Key.N, ctrl);
            _toolbarShortcuts.Register(OpenStyleButton, Key.O, ctrl);
            _toolbarShortcuts.Register(ExportRstButton, Key.E, ctrl);
            _toolbarShortcuts.Register(BodyBoundsButton, Key.D, ctrlShift);
        }

        private bool TryHandleShortcut(object source, Key key, ModifierKeys modifiers, bool repeat)
        {
            if (!(source is Visual visual))
                return false;

            if (IsTextShortcutSource(source))
            {
                // Older aliases belong to the editing components, not the new LCE commands.
                // Do not change global ApplicationCommands gestures (Renga shares WPF).
                return key == Key.Insert && (modifiers == ModifierKeys.Control || modifiers == ModifierKeys.Shift)
                    || modifiers == ModifierKeys.Shift && (key == Key.Delete || key == Key.Enter);
            }

            // Template history retains its own saved-snapshot guard, even when the keyboard
            // command is invoked from an inspector rather than the modeling tree.
            bool redo = key == Key.Z && modifiers == (ModifierKeys.Control | ModifierKeys.Shift);
            if (redo || key == Key.Z && modifiers == ModifierKeys.Control)
            {
                if (CanMoveHistoryFrom(source, redo))
                    _toolbarShortcuts.TryExecute(key, modifiers, repeat: false);
                return true;
            }

            if (_toolbarShortcuts.TryExecute(key, modifiers, repeat))
                return true;
            // Creation shortcuts also work on the inspector selection (especially an
            // existing port), but Shift-only/Alt actions are limited to modeling surfaces.
            if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift)
                && ModelingTools.TryHandleShortcut(key, modifiers, repeat))
                return true;
            if (!IsModelingShortcutSource(source))
                return false;
            if (ModelingTools.TryHandleShortcut(key, modifiers, repeat))
                return true;
            return IsInPane(Scene, visual) && Scene.TryHandleShortcut(key, modifiers, repeat);
        }

        private bool IsTextShortcutSource(object source)
        {
            if (SourcesPane.ContainsTextInput(source) || IsPipeInput(source))
                return true;
            if (!(source is Visual visual))
                return false;
            for (System.Windows.DependencyObject current = visual; current != null; current = VisualTreeHelper.GetParent(current))
            {
                if (current is TextBoxBase || current is ComboBox || current is PasswordBox)
                    return true;
                if (ReferenceEquals(current, this))
                    break;
            }
            return false;
        }
    }
}
