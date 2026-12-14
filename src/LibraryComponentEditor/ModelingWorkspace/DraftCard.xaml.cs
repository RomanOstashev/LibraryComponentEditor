using System;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard : TabControl
    {
        private bool _changingDraft;
        internal ConstructionDraft Draft { get; private set; }
        internal event Action DraftChanged;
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
            DataContext = draft;
            Visibility = draft == null ? Visibility.Collapsed : Visibility.Visible;
            _changingDraft = false;
            DraftChanged?.Invoke();
        }

        internal void RefreshReadOnlyValues(double[] values)
        {
            _changingDraft = true;
            for (int i = 0; i < Draft.Fields.Count; i++)
                Draft.Fields[i].RefreshReadOnlyValue(values[i]);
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
                && input.DataContext is DraftField field && field.TryRead(out _))
                input.SetCurrentValue(TextBox.TextProperty, NumberInput.NormalizeDecimalSeparator(input.Text));
        }

        private void FieldChanged(object sender, TextChangedEventArgs args)
        {
            if (!_changingDraft && Draft != null && ((TextBox)sender).DataContext is DraftField field)
            {
                // TextChanged may be raised before WPF updates the binding source.
                field.Text = ((TextBox)sender).Text;
                DraftChanged?.Invoke();
            }
        }
    }
}
