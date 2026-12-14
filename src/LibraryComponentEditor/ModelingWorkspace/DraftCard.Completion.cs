using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        private TextBox _editingInput;
        private IGrouping<string, StyleParameterOption>[] _completionGroups;
        private StyleParameterOption[] _completionParameters;
        private bool _choosingParameter;
        private bool _inParameters;
        private int _insertionIndex;

        internal bool FinishInlineInput()
        {
            if (_editingInput == null)
                return true;

            var input = _editingInput;
            _editingInput = null;
            CloseCompletion();

            var draft = Draft;
            int index = Fields.Items.IndexOf(input.DataContext);
            if (draft == null || index < 0)
                return true;

            string error = CommitFieldInput?.Invoke(index, input.Text.Trim());
            if (error != null)
            {
                _editingInput = input;
                ShowError(error);
                return false;
            }

            if (Draft == draft)
                input.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            return true;
        }

        internal void FinishInputOnOutsideClick(DependencyObject target)
        {
            var input = _editingInput;
            if (input == null || target == input || input.IsAncestorOf(target)
                || ParameterCompletion.Child.IsAncestorOf(target))
                return;

            if (CancelButton == target || CancelButton.IsAncestorOf(target))
            {
                _editingInput = null;
                CloseCompletion();
                return;
            }

            // A click on a non-focusable surface can leave the text box focused.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (_editingInput == input)
                    FinishInlineInput();
            }));
        }

        private void UpdateCompletion(TextBox input, DraftField field, TextChangedEventArgs args)
        {
            CloseCompletion();
            if (_choosingParameter || field.ParameterChoices.Count == 0 || !input.IsKeyboardFocused
                || !input.Text.TrimStart().StartsWith("=", StringComparison.Ordinal))
                return;

            var change = args.Changes.LastOrDefault();
            if (change == null || change.AddedLength == 0)
                return;

            int end = change.Offset + change.AddedLength;
            int trigger = end - 1;
            while (trigger >= change.Offset && char.IsWhiteSpace(input.Text[trigger]))
                trigger--;
            if (trigger < change.Offset || "=+-*/%^,(".IndexOf(input.Text[trigger]) < 0)
                return;

            _insertionIndex = end;
            _completionGroups = field.ParameterChoices.GroupBy(option => option.Group).ToArray();
            CompletionGroups.ItemsSource = _completionGroups.Select(group => group.First().GroupCaption).ToArray();
            SelectCompletionGroup(0);
            ParameterCompletion.PlacementTarget = input;
            ParameterCompletion.IsOpen = true;
        }

        private void SelectCompletionGroup(int index)
        {
            CompletionGroups.SelectedIndex = index;
            CompletionGroups.ScrollIntoView(CompletionGroups.SelectedItem);
            _inParameters = false;
            _completionParameters = _completionGroups[index].ToArray();
            CompletionParameters.ItemsSource = _completionParameters.Select(option => option.Caption).ToArray();
            CompletionParameters.SelectedIndex = -1;
        }

        private void CloseCompletion()
        {
            ParameterCompletion.IsOpen = false;
            ParameterCompletion.PlacementTarget = null;
        }

        internal bool HandleInlineKey(KeyEventArgs args)
        {
            if (_editingInput == null || args.OriginalSource != _editingInput)
                return false;

            if (ParameterCompletion.IsOpen)
            {
                switch (args.Key)
                {
                    case Key.Up:
                    case Key.Down:
                        int step = args.Key == Key.Up ? -1 : 1;
                        if (_inParameters)
                        {
                            CompletionParameters.SelectedIndex = MoveSelection(CompletionParameters, step);
                            CompletionParameters.ScrollIntoView(CompletionParameters.SelectedItem);
                        }
                        else
                            SelectCompletionGroup(MoveSelection(CompletionGroups, step));
                        return true;
                    case Key.Left when _inParameters:
                        _inParameters = false;
                        CompletionParameters.SelectedIndex = -1;
                        return true;
                    case Key.Right:
                    case Key.Enter when !_inParameters:
                        _inParameters = true;
                        CompletionParameters.SelectedIndex = Math.Max(CompletionParameters.SelectedIndex, 0);
                        CompletionParameters.ScrollIntoView(CompletionParameters.SelectedItem);
                        return true;
                    case Key.Enter:
                        InsertParameter(CompletionParameters.SelectedIndex);
                        return true;
                    case Key.Escape:
                        CloseCompletion();
                        return true;
                }
            }

            if (args.Key == Key.Enter)
            {
                FinishInlineInput();
                return true;
            }
            if (args.Key != Key.Escape)
                return false;

            var input = _editingInput;
            _editingInput = null;
            input.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            DraftChanged?.Invoke();
            return true;
        }

        private static int MoveSelection(ListBox list, int step) =>
            Math.Max(0, Math.Min(list.SelectedIndex + step, list.Items.Count - 1));

        private void ClickCompletionGroup(object sender, MouseButtonEventArgs args)
        {
            int index = GetClickedIndex(CompletionGroups, args);
            if (index < 0)
                return;
            args.Handled = true;
            SelectCompletionGroup(index);
        }

        private void ClickCompletionParameter(object sender, MouseButtonEventArgs args)
        {
            int index = GetClickedIndex(CompletionParameters, args);
            if (index < 0)
                return;
            args.Handled = true;
            InsertParameter(index);
        }

        private static int GetClickedIndex(ListBox list, MouseButtonEventArgs args) =>
            args.OriginalSource is DependencyObject element && ItemsControl.ContainerFromElement(list, element) is ListBoxItem item
                ? list.ItemContainerGenerator.IndexFromContainer(item) : -1;

        private void InsertParameter(int index)
        {
            if (index < 0 || _editingInput == null || !(_editingInput.DataContext is DraftField field))
                return;

            var input = _editingInput;
            string path = ParameterFormula.DisplayPath(_completionParameters[index], field.ParameterChoices);
            input.Select(_insertionIndex, 0);
            _choosingParameter = true;
            input.SelectedText = path;
            _choosingParameter = false;
            input.Select(_insertionIndex + path.Length, 0);
            CloseCompletion();
        }
    }
}
