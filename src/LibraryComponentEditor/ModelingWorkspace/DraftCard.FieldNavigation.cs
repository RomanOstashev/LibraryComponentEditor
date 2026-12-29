using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        private void NavigateFieldValues(object sender, KeyEventArgs args)
        {
            var modifiers = args.KeyboardDevice.Modifiers;
            if (!args.Handled && args.Key == Key.Tab
                && (modifiers == ModifierKeys.None || modifiers == ModifierKeys.Shift)
                && args.OriginalSource is FrameworkElement input)
                args.Handled = TryNavigateFieldValue(input, modifiers == ModifierKeys.Shift);
        }

        private bool TryNavigateFieldValue(FrameworkElement input, bool backward)
        {
            if (!(input is FormulaInput || input is ComboBox choice && !choice.IsDropDownOpen))
                return false;
            int index = Fields.Items.IndexOf(input.DataContext);
            if (index < 0)
                return false;
            int next = AdjacentEditableRow(index, backward ? -1 : 1);
            if (next < 0 || next >= Fields.Items.Count)
            {
                // Leave normal focus traversal intact at the ends, but do not abandon
                // an invalid expression merely because there is no adjacent input.
                return input == _editingInput && TryGetActiveField(_editingInput, out var endField)
                    && !FinishFieldInput(_editingInput, endField, PortEditFinished);
            }

            // A saved argument may reload all the rows when its formula is committed.
            // Commit a placed port now, not via a callback after focus has moved.
            // Re-find the next value after committing, not from stale row containers.
            bool guarded = DraftInputGuard.IsActive(this);
            DraftInputGuard.SetActive(this, true);
            try
            {
                if (input is FormulaInput formula && TryGetActiveField(formula, out var field)
                    && !FinishFieldInput(formula, field, PortNavigationEditFinished))
                    return true;

                if (Fields.IsVisible && next < Fields.Items.Count)
                    FocusFieldValue(next);
                return true;
            }
            finally
            {
                DraftInputGuard.SetActive(this, guarded);
            }
        }

        private int AdjacentEditableRow(int index, int step)
        {
            int next = index + step;
            while (next >= 0 && next < Fields.Items.Count
                && Fields.Items[next] is DraftField field && field.IsInputReadOnly)
                next += step;
            return next;
        }

        private void FocusFieldValue(int index)
        {
            var item = Fields.Items[index];
            Fields.ScrollIntoView(item, FieldValueColumn);
            Fields.UpdateLayout();
            if (!(FieldValueColumn.GetCellContent(item) is ContentPresenter content) || content.ContentTemplate == null)
                return;
            string name = item is ChoiceRow row
                ? row.IsBaseSelector ? "CylinderBaseChoice" : "PlacementReferenceChoice"
                : "ValueInput";
            if (content.ContentTemplate.FindName(name, content) is Control value && value.IsVisible && value.IsEnabled)
                value.Focus();
        }
    }
}
