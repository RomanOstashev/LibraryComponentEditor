using System.Windows;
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
            _toolbarShortcuts.Register(UndoModelingButton, Key.Z, ctrl, allowRepeat: true);
            _toolbarShortcuts.Register(RedoModelingButton, Key.Z, ctrlShift, allowRepeat: true);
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

            // The same buttons and guarded command handlers own all template actions,
            // including history; only history opts into keyboard auto-repeat.
            if (_toolbarShortcuts.TryExecute(key, modifiers, repeat))
                return true;
            // Keep the STDL result and cancellation pane separate from modeling.
            if (IsInPane(SourcesPane.Validation, visual))
                return false;

            // Creation shortcuts also work on the inspector selection (especially an
            // existing port), but Shift-only/Alt actions are limited to modeling surfaces.
            bool modeling = IsModelingShortcutSource(source);
            if ((modeling || modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
                && ModelingTools.TryHandleShortcut(key, modifiers, repeat))
                return true;
            if (!modeling)
                return false;
            return IsInPane(Scene, visual) && Scene.TryHandleShortcut(key, modifiers, repeat);
        }

        private bool IsTextShortcutSource(object source)
        {
            if (SourcesPane.ContainsTextInput(source) || IsPipeInput(source))
                return true;
            if (!(source is Visual visual))
                return false;
            for (DependencyObject current = visual; current != null; current = VisualTreeHelper.GetParent(current))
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
