using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        private void NavigateFieldValues(object sender, KeyEventArgs args)
        {
            var modifiers = Keyboard.Modifiers;
            if (args.Handled || args.Key != Key.Tab || (modifiers != ModifierKeys.None && modifiers != ModifierKeys.Shift)
                || !(args.OriginalSource is FrameworkElement input)
                || !(input is FormulaInput || input is ComboBox choice && !choice.IsDropDownOpen))
                return;

            int index = Fields.Items.IndexOf(input.DataContext);
            if (index < 0)
                return;
            int step = modifiers == ModifierKeys.Shift ? -1 : 1;
            int next = index + step;
            while (next >= 0 && next < Fields.Items.Count
                && Fields.Items[next] is DraftField readOnly && readOnly.IsInputReadOnly)
                next += step;
            if (next < 0 || next >= Fields.Items.Count)
            {
                // Leave normal focus traversal intact at the ends, but do not abandon
                // an invalid expression merely because there is no adjacent input.
                if (input == _editingInput && TryGetActiveField(_editingInput, out var endField)
                    && !FinishFieldInput(_editingInput, endField))
                    args.Handled = true;
                return;
            }

            args.Handled = true;
            // A saved argument may reload all the rows when its formula is committed.
            // Re-find the next value after committing, not from stale row containers.
            bool guarded = DraftInputGuard.IsActive(this);
            DraftInputGuard.SetActive(this, true);
            try
            {
                if (input is FormulaInput formula && TryGetActiveField(formula, out var field)
                    && !FinishFieldInput(formula, field))
                    return;

                if (!Fields.IsVisible || next >= Fields.Items.Count)
                    return;
                var item = Fields.Items[next];
                var column = Fields.Columns[1];
                Fields.ScrollIntoView(item, column);
                Fields.UpdateLayout();
                if (!(column.GetCellContent(item) is ContentPresenter content) || content.ContentTemplate == null)
                    return;
                string name = item is ChoiceRow row
                    ? row.IsBaseSelector ? "CylinderBaseChoice" : "PlacementReferenceChoice"
                    : "ValueInput";
                if (content.ContentTemplate.FindName(name, content) is Control value && value.IsVisible && value.IsEnabled)
                    value.Focus();
            }
            finally
            {
                DraftInputGuard.SetActive(this, guarded);
            }
        }

        internal bool HandleInlineKey(KeyEventArgs args)
        {
            // WPF can temporarily close a popup while its parameter list is being laid out.
            if (_completionInput != null && args.OriginalSource == _completionInput)
            {
                switch (args.Key)
                {
                    case Key.Up:
                    case Key.Down:
                        _navigatingCompletion = true;
                        int step = args.Key == Key.Up ? -1 : 1;
                        if (_inParameters)
                        {
                            CompletionParameters.SelectedIndex = MoveSelection(CompletionParameters, step);
                            CompletionParameters.ScrollIntoView(CompletionParameters.SelectedItem);
                        }
                        else
                            SelectCompletionGroup(MoveSelection(CompletionGroups, step), showParameters: false);
                        return true;
                    case Key.Left when CompletionParameters.Visibility == Visibility.Visible:
                        SelectCompletionGroup(CompletionGroups.SelectedIndex, showParameters: false);
                        return true;
                    case Key.Right when _navigatingCompletion || _completionInput.Text.Trim() == "=":
                    case Key.Enter when CompletionParameters.Visibility != Visibility.Visible || CompletionParameters.SelectedIndex < 0:
                        _navigatingCompletion = true;
                        if (!_inParameters)
                            SelectCompletionGroup(CompletionGroups.SelectedIndex, showParameters: true);
                        _inParameters = true;
                        CompletionParameters.SelectedIndex = Math.Max(CompletionParameters.SelectedIndex, 0);
                        CompletionParameters.ScrollIntoView(CompletionParameters.SelectedItem);
                        KeepCompletionOpen(_completionInput);
                        return true;
                    case Key.Enter:
                        InsertParameter(CompletionParameters.SelectedIndex);
                        return true;
                    case Key.Escape:
                        CloseCompletion();
                        return true;
                    case Key.Left:
                    case Key.Right:
                    case Key.Home:
                    case Key.End:
                        CloseCompletion();
                        return false;
                }
            }

            if (_editingInput == null || args.OriginalSource != _editingInput)
                return false;
            if (args.Key == Key.Enter)
            {
                if (FinishInlineInput() && Draft?.IsPort == true)
                {
                    if (Draft.IsPlacedPort)
                        PortEditFinished?.Invoke();
                    else
                        InitialPortApplyRequested?.Invoke();
                }
                return true;
            }
            if (args.Key != Key.Escape)
                return false;

            var input = _editingInput;
            _editingInput = null;
            input.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            NotifyDraftChanged();
            return true;
        }

        private void KeepCompletionOpen(TextBox input)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (input?.IsKeyboardFocused == true && _completionInput == input && !ParameterCompletion.IsOpen)
                    ParameterCompletion.IsOpen = true;
            }));
        }

        private static int MoveSelection(ListBox list, int step) =>
            Math.Max(0, Math.Min(list.SelectedIndex + step, list.Items.Count - 1));

        private void HoverCompletionGroup(object sender, MouseEventArgs args)
        {
            int index = GetItemIndex(CompletionGroups, args);
            if (index >= 0 && (index != CompletionGroups.SelectedIndex || CompletionParameters.Visibility != Visibility.Visible))
                SelectCompletionGroup(index, showParameters: true);
        }

        private void ClickCompletionGroup(object sender, MouseButtonEventArgs args)
        {
            int index = GetItemIndex(CompletionGroups, args);
            if (index < 0)
                return;
            args.Handled = true;
            SelectCompletionGroup(index, showParameters: true);
        }

        private void ClickCompletionParameter(object sender, MouseButtonEventArgs args)
        {
            int index = GetItemIndex(CompletionParameters, args);
            if (index < 0)
                return;
            args.Handled = true;
            InsertParameter(index);
        }

        private static int GetItemIndex(ListBox list, MouseEventArgs args) =>
            args.OriginalSource is DependencyObject element && ItemsControl.ContainerFromElement(list, element) is ListBoxItem item
                ? list.ItemContainerGenerator.IndexFromContainer(item) : -1;
    }
}
