using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard : TabControl
    {
        private bool _changingDraft;
        private IReadOnlyList<StyleParameterOption> _parameterChoices;
        internal ConstructionDraft Draft { get; private set; }
        internal event Action DraftChanged;
        internal Func<int, string, string> CommitFieldInput { get; set; }
        internal event Action WorkPlanePointRequested;
        internal event Action ApplyRequested;
        internal event Action CancelRequested;

        public DraftCard()
        {
            InitializeComponent();
        }

        internal void ShowDraft(ConstructionDraft draft)
        {
            _changingDraft = true;
            CloseCompletion();
            _editingInput = null;
            Draft = draft;
            _parameterChoices = null;
            DataContext = draft;
            RotationAxis.Visibility = draft?.IsRotation == true ? Visibility.Visible : Visibility.Collapsed;
            if (draft?.IsRotation == true)
                ShowAxisPreset();
            Visibility = draft == null ? Visibility.Collapsed : Visibility.Visible;
            _changingDraft = false;
            DraftChanged?.Invoke();
        }

        internal void SetParameterChoices(IReadOnlyList<StyleParameterOption> choices)
        {
            if (Draft == null || ReferenceEquals(choices, _parameterChoices))
                return;
            _parameterChoices = choices;
            foreach (var field in Draft.Fields)
                field.SetParameterChoices(choices);
        }

        internal void RefreshReadOnlyValues(StyleParameterValues parameters, double[] values, StyleParameterOption[] savedParameters, string[] savedFormulas)
        {
            _changingDraft = true;
            for (int i = 0; i < Draft.Fields.Count; i++)
                Draft.Fields[i].RefreshReadOnlyValue(parameters, values?[i], savedParameters?[i], savedFormulas?[i]);
            _changingDraft = false;
            DraftChanged?.Invoke();
        }

        internal void ChooseDraftParameter(int index, StyleParameterOption option)
        {
            _changingDraft = true;
            Draft.Fields[index].ChooseParameter(option);
            _changingDraft = false;
            DraftChanged?.Invoke();
        }

        internal void ChangeDraftExpression(Action change)
        {
            _changingDraft = true;
            change();
            _changingDraft = false;
            DraftChanged?.Invoke();
        }

        private void ChooseAxis(object sender, SelectionChangedEventArgs args)
        {
            if (_changingDraft || Draft?.IsRotation != true || AxisPreset.SelectedIndex < 0 || AxisPreset.SelectedIndex >= 3)
                return;

            ChangeDraftExpression(() =>
            {
                for (int i = 0; i < 3; i++)
                    Draft.Fields[i + 3].SetLiteral(i == AxisPreset.SelectedIndex ? 1 : 0);
            });
        }

        private void ShowAxisPreset()
        {
            var direction = Draft.Fields.Skip(3).Take(3)
                .Select(field => field.TryRead(null, out double value) ? value : double.NaN).ToArray();
            int axis = Array.IndexOf(direction, 1d);
            AxisPreset.SelectedIndex = axis >= 0 && direction.Count(value => value == 0) == 2 ? axis : 3;
            AxisPreset.IsEnabled = Draft.Fields.Skip(3).Take(3).All(field => !field.IsReadOnly);
        }

        internal void SetCanApply(bool canApply) => ApplyButton.IsEnabled = canApply;

        internal void SetCanPickPoint(bool canPick) => PickPointButton.IsEnabled = canPick;

        private void RequestWorkPlanePoint(object sender, RoutedEventArgs args) => WorkPlanePointRequested?.Invoke();

        private void RequestApply(object sender, RoutedEventArgs args) => ApplyRequested?.Invoke();
        private void RequestCancel(object sender, RoutedEventArgs args) => CancelRequested?.Invoke();

        internal void ShowError(string error)
        {
            DraftError.Text = error;
            DraftError.Visibility = string.IsNullOrEmpty(error) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SelectFieldRow(object sender, KeyboardFocusChangedEventArgs args) =>
            Fields.SelectedItem = ((TextBox)sender).DataContext;

        private void NormalizeField(object sender, RoutedEventArgs args)
        {
            var input = (TextBox)sender;
            if (_changingDraft || Draft == null || !(input.DataContext is DraftField field)
                || !Draft.Fields.Contains(field))
                return;

            if (input == _completionInput)
                CloseCompletion();
            if (input == _editingInput)
                FinishInlineInput();
            else if (!field.IsReadOnly && input.Text.IndexOf(',') >= 0 && field.TryRead(null, out _))
            {
                field.Text = NumberInput.NormalizeDecimalSeparator(input.Text);
                input.SetCurrentValue(TextBox.TextProperty, field.Text);
            }
        }

        private void FieldChanged(object sender, TextChangedEventArgs args)
        {
            var input = (TextBox)sender;
            if (_changingDraft || Draft == null || !(input.DataContext is DraftField field)
                || !Draft.Fields.Contains(field) || field.IsInputReadOnly)
                return;

            if (input.Text == field.Text)
            {
                if (_editingInput == input)
                {
                    _editingInput = null;
                    CloseCompletion();
                    DraftChanged?.Invoke();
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
                return;
            }

            _editingInput = null;
            CloseCompletion();
            field.Text = input.Text;
            if (Draft.IsRotation)
            {
                _changingDraft = true;
                ShowAxisPreset();
                _changingDraft = false;
            }
            DraftChanged?.Invoke();
        }
    }
}
