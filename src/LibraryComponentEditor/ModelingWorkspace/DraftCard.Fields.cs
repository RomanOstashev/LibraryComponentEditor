using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        internal bool ShowsCustomAxis => Draft?.IsRotation == true && AxisPreset.SelectedIndex == 3;
        private StyleParameterValues _parameterChoices;

        // A selector shares the entry table's presentation contract but is
        // never a numeric field or a source-argument index.
        private abstract class ChoiceRow
        {
            public abstract string Label { get; }
            public virtual bool IsBaseSelector => false;
            public virtual bool IsPlacementSelector => false;
            public bool WrapLabel => false;
            public bool IsInputReadOnly => true;
            public bool HasParameter => false;
            public string InputToolTip => null;
            public string ValueHint => "";
            public string Text => "";
            public virtual int SelectedIndex => -1;
        }

        private void RefreshFields()
        {
            var draft = Draft;
            _baseChoiceRow = null;
            _placementChoiceRow = null;
            if (draft?.IsNamedTransform == true)
            {
                _placementChoiceRow = new PlacementChoiceRow(draft);
                Fields.ItemsSource = new[] { _placementChoiceRow };
            }
            else if (draft?.IsPrimitive == true)
            {
                var fields = IsPlacementSelected ? draft.Fields.Skip(draft.OriginIndex) : draft.Fields.Take(draft.OriginIndex);
                var rows = fields.Cast<object>();
                if (!IsPlacementSelected && LuaPrimitiveSignatures.IsCylinder(draft.Operation))
                {
                    _baseChoiceRow = new CylinderBaseRow(draft.Operation);
                    rows = new object[] { _baseChoiceRow }.Concat(rows);
                }
                if (draft.SupportsNamedPlacement)
                {
                    _placementChoiceRow = new PlacementChoiceRow(draft);
                    rows = rows.Append(_placementChoiceRow);
                }
                Fields.ItemsSource = rows.ToArray();
            }
            else if (draft?.IsRotation == true && !ShowsCustomAxis)
                Fields.ItemsSource = draft.Fields.Skip(6);
            else
                Fields.ItemsSource = draft?.Fields;
            Fields.Visibility = draft == null || draft.IsClone || draft.IsBoolean ? Visibility.Collapsed : Visibility.Visible;
            RefreshPrismTools();
            RefreshPlacementControls();
        }

        internal void SetParameterChoices(StyleParameterValues choices)
        {
            if (Draft == null || ReferenceEquals(choices, _parameterChoices))
                return;
            _parameterChoices = choices;
            foreach (var field in Draft.Fields)
                field.SetParameterChoices(choices, Draft.IsPort,
                    refreshDisplay: CanRefreshFieldDisplay(field));
        }

        internal void RefreshReadOnlyValues(StyleParameterValues parameters, double[] values, StyleParameterOption[] savedParameters, string[] savedFormulas)
        {
            UpdateDraftAndNotify(() =>
            {
                for (int i = 0; i < Draft.Fields.Count; i++)
                {
                    var field = Draft.Fields[i];
                    field.RefreshReadOnlyValue(parameters, values?[i], savedParameters?[i], savedFormulas?[i],
                        refreshDisplay: CanRefreshFieldDisplay(field));
                }
            });
        }

        // Updating available parameters or resolved values is independent of
        // replacing the text while the user is still editing an expression.
        private bool CanRefreshFieldDisplay(DraftField field) =>
            !ReferenceEquals(field, _editingInput?.DataContext);

        internal void ChooseDraftParameter(int index, StyleParameterOption option) =>
            UpdateDraftAndNotify(() => Draft.Fields[index].ChooseParameter(option));

        private void ChooseAxis(object sender, SelectionChangedEventArgs args)
        {
            if (_changingDraft || Draft?.IsRotation != true || AxisPreset.SelectedIndex < 0)
                return;

            UpdateDraftAndNotify(() =>
            {
                if (!ShowsCustomAxis)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        Draft.Fields[i].SetLiteral(0);
                        Draft.Fields[i + 3].SetLiteral(i == AxisPreset.SelectedIndex ? 1 : 0);
                    }
                }
                RefreshFields();
            });
        }

        private void ShowAxisPreset()
        {
            var axis = Draft.Fields.Take(6)
                .Select(field => field.TryRead(null, out double value) ? value : double.NaN).ToArray();
            int direction = Array.IndexOf(axis, 1d, 3) - 3;
            bool literal = Draft.Fields.Take(6).All(field => !field.IsReadOnly);
            AxisPreset.SelectedIndex = literal && direction >= 0 && axis.Count(value => value == 0) == 5 ? direction : 3;
            AxisPreset.IsEnabled = literal;
        }

        private void SelectFieldRow(object sender, KeyboardFocusChangedEventArgs args) =>
            Fields.SelectedItem = ((TextBox)sender).DataContext;

        private bool TryGetActiveField(TextBox input, out DraftField field)
        {
            field = input.DataContext as DraftField;
            return !_changingDraft && Draft != null && field != null && Draft.Fields.Contains(field);
        }

        private void NormalizeField(object sender, RoutedEventArgs args)
        {
            var input = (TextBox)sender;
            if (DraftInputGuard.IsActive(input) || !TryGetActiveField(input, out var field))
                return;

            FinishFieldInput(input, field, PortEditFinished);
        }

        private bool FinishFieldInput(TextBox input, DraftField field, Action finishPortEdit)
        {
            if (input == _completionInput)
                CloseCompletion();
            if (input == _editingInput)
            {
                if (!FinishInlineInput())
                    return false;
                if (Draft?.IsPort == true)
                    finishPortEdit?.Invoke();
                return true;
            }
            if (!field.IsReadOnly && input.Text.IndexOf(',') >= 0 && field.TryRead(null, out _))
            {
                field.Text = NumberInput.NormalizeDecimalSeparator(input.Text);
                input.SetCurrentValue(TextBox.TextProperty, field.Text);
            }
            if (Draft?.IsPort == true)
                finishPortEdit?.Invoke();
            else if (Draft?.TargetId.HasValue == true && !Draft.IsTransform && !Draft.UsesDeferredEdits)
                PrimitiveEditFinished?.Invoke();
            return true;
        }

        private void FieldChanged(object sender, TextChangedEventArgs args)
        {
            var input = (TextBox)sender;
            if (!TryGetActiveField(input, out var field) || field.IsInputReadOnly)
                return;

            if (input.Text == field.Text)
            {
                if (_editingInput == input)
                {
                    _editingInput = null;
                    CloseCompletion();
                    NotifyDraftChanged();
                }
                return;
            }

            if (_editingInput != null && _editingInput != input)
            {
                var previous = _editingInput;
                _editingInput = null;
                previous.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
                CloseCompletion();
            }

            string text = input.Text.TrimStart();
            if (field.CanEditExpression && (text.StartsWith("=", StringComparison.Ordinal)
                || text.Length == 0 || field.IsReadOnly))
            {
                _editingInput = input;
                UpdateCompletion(input, field, args);
                if (Draft.IsPort)
                    NotifyDraftChanged();
                return;
            }

            _editingInput = null;
            CloseCompletion();
            field.Text = input.Text;
            NotifyDraftChanged();
        }
    }
}
