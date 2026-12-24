using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        private TextBox _editingInput;
        internal bool HasPendingDeferredInput => Draft?.RequiresDeferredDiscardConfirmation == true && _editingInput != null;
        private TextBox _completionInput;
        private IGrouping<string, StyleParameterOption>[] _completionGroups;
        private StyleParameterOption[] _completionParameters;
        private bool _choosingParameter;
        private bool _inParameters;
        private bool _navigatingCompletion;
        private int _insertionIndex;
        private int _replacementLength;
        private string _insertionPrefix;

        internal bool FinishInlineInput()
        {
            if (_editingInput == null)
                return true;

            var input = _editingInput;
            _editingInput = null;
            CloseCompletion();

            var draft = Draft;
            int index = Array.IndexOf(draft?.Fields.ToArray() ?? Array.Empty<DraftField>(), input.DataContext);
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
            bool port = Draft?.IsPort == true;
            var input = _completionInput ?? _editingInput ?? (port ? Keyboard.FocusedElement as FormulaInput : null);
            if (input == null || target == input || target is Visual
                && (input.IsAncestorOf(target) || ParameterCompletion.Child.IsAncestorOf(target)))
                return;

            if (CancelButton == target || target is Visual && CancelButton.IsAncestorOf(target))
            {
                _editingInput = null;
                CloseCompletion();
                return;
            }

            // A click on a non-focusable surface can leave the text box focused.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (_completionInput == input)
                    CloseCompletion();
                bool finished = _editingInput != input || FinishInlineInput();
                if (port && finished)
                    PortEditFinished?.Invoke();
            }));
        }

        internal bool OpenCompletionAtCaret(object origin)
        {
            if (!(origin is FormulaInput input) || input.IsReadOnly || !(input.DataContext is DraftField field)
                || !field.CanEditExpression || field.ParameterChoices.Count == 0)
                return false;

            string text = input.Text;
            int marker = text.IndexOf('=');
            if (!text.TrimStart().StartsWith("=", StringComparison.Ordinal))
            {
                ShowCompletion(input, field, 0, text.Length, "=", navigate: true);
                return true;
            }
            int start = Math.Max(input.SelectionStart, marker + 1);
            int end = Math.Max(start, input.SelectionStart + input.SelectionLength);
            if (input.SelectionLength == 0)
            {
                var reference = ParameterFormula.For(field.ParameterChoices).ReferencesIn(text)
                    .FirstOrDefault(match => match.Start <= start && start <= match.Start + match.Length);
                if (reference.Option != null)
                {
                    start = reference.Start;
                    end = reference.Start + reference.Length;
                }
                else
                {
                    // Replace a number or an unfinished name at the caret.
                    while (start > marker + 1 && IsNameCharacter(text[start - 1]))
                        start--;
                    while (end < text.Length && IsNameCharacter(text[end]))
                        end++;
                }
            }
            ShowCompletion(input, field, start, end - start, "", navigate: true);
            return true;
        }

        private static bool IsNameCharacter(char value) => char.IsLetterOrDigit(value) || value == '_' || value == '.';

        private void UpdateCompletion(TextBox input, DraftField field, TextChangedEventArgs args)
        {
            if (_choosingParameter)
                return;
            CloseCompletion();
            if (field.ParameterChoices.Count == 0 || !input.IsKeyboardFocused
                || !input.Text.TrimStart().StartsWith("=", StringComparison.Ordinal))
                return;

            var change = args.Changes.LastOrDefault();
            if (change == null || change.AddedLength == 0)
                return;

            int end = Math.Min(change.Offset + change.AddedLength, input.Text.Length);
            int trigger = end - 1;
            while (trigger >= 0 && char.IsWhiteSpace(input.Text[trigger]))
                trigger--;
            if (trigger < 0 || "=+-*/%^,(".IndexOf(input.Text[trigger]) < 0)
                return;

            int next = end;
            while (next < input.Text.Length && char.IsWhiteSpace(input.Text[next]))
                next++;
            if (next < input.Text.Length && input.Text[next] != ')' && input.Text[next] != ',')
                return;

            ShowCompletion(input, field, end, 0, "", navigate: false);
        }

        private void ShowCompletion(TextBox input, DraftField field, int start, int length, string prefix, bool navigate)
        {
            _completionInput = input;
            _navigatingCompletion = navigate;
            _insertionIndex = start;
            _replacementLength = length;
            _insertionPrefix = prefix;
            _completionGroups = field.ParameterChoices.GroupBy(option => option.Group).ToArray();
            CompletionGroups.ItemsSource = _completionGroups.Select(group => group.First().GroupCaption).ToArray();
            SelectCompletionGroup(0, showParameters: false);
            ParameterCompletion.PlacementTarget = input;
            ParameterCompletion.IsOpen = true;
        }

        private void SelectCompletionGroup(int index, bool showParameters)
        {
            CompletionGroups.SelectedIndex = index;
            CompletionGroups.ScrollIntoView(CompletionGroups.SelectedItem);
            _inParameters = showParameters && _navigatingCompletion;
            CompletionParameters.Visibility = showParameters ? Visibility.Visible : Visibility.Collapsed;
            _completionParameters = _completionGroups[index].ToArray();
            CompletionParameters.ItemsSource = _completionParameters;
            CompletionParameters.SelectedIndex = _inParameters ? 0 : -1;

            if (showParameters && CompletionGroups.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
            {
                double top = item.TranslatePoint(new Point(), CompletionGroups).Y;
                CompletionParameters.Margin = new Thickness(1, Math.Max(0, top - 3), 0, 0);
            }
        }

        private void CloseCompletion()
        {
            _completionInput = null;
            ParameterCompletion.IsOpen = false;
            ParameterCompletion.PlacementTarget = null;
        }

        internal void DismissCompletionForCaretMove(object origin)
        {
            if (origin == _completionInput)
                CloseCompletion();
        }

        private void MoveCaretWithMouse(object sender, MouseButtonEventArgs args) =>
            DismissCompletionForCaretMove(sender);

        private void InsertParameter(int index)
        {
            var input = _completionInput;
            if (index < 0 || input == null || !(input.DataContext is DraftField field))
                return;

            string path = _insertionPrefix + ParameterFormula.DisplayPath(_completionParameters[index], field.ParameterChoices);
            int start = _insertionIndex;
            int length = _replacementLength;
            _choosingParameter = true;
            try
            {
                // Commit the insertion before closing the popup can change keyboard focus.
                input.Select(start, length);
                input.SelectedText = path;
                input.CaretIndex = start + path.Length;
            }
            finally
            {
                _choosingParameter = false;
                CloseCompletion();
            }
        }
    }
}
