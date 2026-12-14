using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard : TabControl
    {
        private bool _changingDraft;
        private IReadOnlyList<StyleParameterOption> _parameterChoices;
        internal ConstructionDraft Draft { get; private set; }
        internal event Action DraftChanged;
        internal event Action<int, StyleParameterOption> ParameterChosen;
        internal event Action<int> FormulaRequested;
        internal event Action<int> FreezeRequested;
        internal event Action ApplyRequested;
        internal event Action CancelRequested;

        public DraftCard()
        {
            InitializeComponent();
        }

        internal void ShowDraft(ConstructionDraft draft)
        {
            _changingDraft = true;
            Draft = draft;
            _parameterChoices = null;
            DataContext = draft;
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

        internal void RefreshReadOnlyValues(StyleParameterValues parameters, double[] values, StyleParameterOption[] savedParameters)
        {
            _changingDraft = true;
            for (int i = 0; i < Draft.Fields.Count; i++)
                Draft.Fields[i].RefreshReadOnlyValue(parameters, values?[i], savedParameters?[i]);
            _changingDraft = false;
            DraftChanged?.Invoke();
        }

        private void OpenParameterChoices(object sender, RoutedEventArgs args)
        {
            var button = (Button)sender;
            if (!(button.DataContext is DraftField field) || Draft == null || !field.CanEditExpression)
                return;
            Fields.SelectedItem = field;
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            foreach (var group in field.ParameterChoices.GroupBy(option => option.Group))
            {
                var groupMenu = new MenuItem { Header = group.First().GroupCaption };
                foreach (var option in group)
                {
                    var item = new MenuItem { Header = option.Caption, ToolTip = option.Path };
                    item.Click += (source, clicked) => ChooseParameter(field, option);
                    groupMenu.Items.Add(item);
                }
                menu.Items.Add(groupMenu);
            }
            var formula = new MenuItem { Header = "Задать формулу" };
            formula.Click += (source, clicked) => FormulaRequested?.Invoke(Fields.Items.IndexOf(field));
            menu.Items.Add(formula);
            if (field.CanFreeze)
            {
                var freeze = new MenuItem { Header = "Заменить связь числом" };
                freeze.Click += (source, clicked) => FreezeRequested?.Invoke(Fields.Items.IndexOf(field));
                menu.Items.Add(freeze);
            }
            button.ContextMenu = menu;
            menu.IsOpen = true;
        }

        private void ChooseParameter(DraftField field, StyleParameterOption option)
        {
            if (Draft == null || !Draft.Fields.Contains(field) || !(field.FindParameterChoice(option) is StyleParameterOption current))
                return;

            int index = Fields.Items.IndexOf(field);
            ParameterChosen?.Invoke(index, current);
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

        internal void SetCanApply(bool canApply) => ApplyButton.IsEnabled = canApply;

        private void RequestApply(object sender, RoutedEventArgs args) => ApplyRequested?.Invoke();
        private void RequestCancel(object sender, RoutedEventArgs args) => CancelRequested?.Invoke();

        internal void ShowError(string error)
        {
            DraftError.Text = error;
            DraftError.Visibility = string.IsNullOrEmpty(error) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SelectFieldRow(object sender, RoutedEventArgs args) =>
            Fields.SelectedItem = ((TextBox)sender).DataContext;

        private void NormalizeField(object sender, RoutedEventArgs args)
        {
            var input = (TextBox)sender;
            if (!_changingDraft && Draft != null && input.Text.IndexOf(',') >= 0
                && input.DataContext is DraftField field && !field.IsReadOnly && field.TryRead(null, out _))
                input.SetCurrentValue(TextBox.TextProperty, NumberInput.NormalizeDecimalSeparator(input.Text));
        }

        private void FieldChanged(object sender, TextChangedEventArgs args)
        {
            if (!_changingDraft && Draft != null && ((TextBox)sender).DataContext is DraftField field && !field.IsReadOnly)
            {
                // TextChanged may be raised before WPF updates the binding source.
                field.Text = ((TextBox)sender).Text;
                DraftChanged?.Invoke();
            }
        }
    }
}
