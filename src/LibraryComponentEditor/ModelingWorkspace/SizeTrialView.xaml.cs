using System;
using System.Collections.Generic;
using System.Globalization;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class SizeTrialView : UserControl
    {
        private TrialRow[] _rows = Array.Empty<TrialRow>();
        private bool _updating;
        internal event Action<IReadOnlyDictionary<(string Group, string Name), double>> Changed;

        public SizeTrialView() => InitializeComponent();

        internal void Reset()
        {
            _updating = true;
            TrialEnabled.IsChecked = false;
            _rows = Array.Empty<TrialRow>();
            TrialNames.ItemsSource = _rows;
            TrialError.Text = "";
            ResetTrialsButton.IsEnabled = false;
            _updating = false;
        }

        internal void SetOptions(StyleParameterOption[] options)
        {
            if (_rows.Select(row => row.Option).SequenceEqual(options))
                return;

            var previous = _rows.ToDictionary(row => (row.Option.Group, row.Option.Name));
            _updating = true;
            _rows = options.Select(option =>
            {
                previous.TryGetValue((option.Group, option.Name), out var row);
                return new TrialRow(option, row?.Text);
            }).ToArray();
            TrialNames.ItemsSource = _rows;
            if (_rows.Length == 0)
                TrialEnabled.IsChecked = false;
            _updating = false;
            Publish();
        }

        internal void ShowError(string error) => TrialError.Text = error ?? "";

        private void TrialChanged(object sender, RoutedEventArgs args) => Publish();

        private void ValueChanged(object sender, TextChangedEventArgs args)
        {
            var input = (TextBox)sender;
            if (_updating || !(input.DataContext is TrialRow row))
                return;
            row.Text = input.Text;
            Publish();
        }

        private void ResetValues(object sender, RoutedEventArgs args)
        {
            _updating = true;
            foreach (var row in _rows)
                row.Text = "";
            _updating = false;
            Publish();
        }

        private void Publish()
        {
            if (_updating || ResetTrialsButton == null)
                return;
            ResetTrialsButton.IsEnabled = _rows.Any(row => !string.IsNullOrWhiteSpace(row.Text));
            if (TrialEnabled.IsChecked != true)
            {
                Changed?.Invoke(null);
                return;
            }

            var proposed = new Dictionary<(string Group, string Name), double>();
            foreach (var row in _rows)
            {
                if (string.IsNullOrWhiteSpace(row.Text))
                    continue;
                bool integer = row.Option.Type == "Integer";
                bool valid = integer ? NumberInput.TryReadExactInteger(row.Text, out double value)
                    : NumberInput.TryReadReal(row.Text, out value);
                if (!valid)
                {
                    ShowError(integer ? $"Введите целое число, точно представимое в 3D-предпросмотре, для «{row.Option.Path}»."
                        : $"Введите число для «{row.Option.Path}».");
                    return;
                }
                proposed.Add((row.Option.Group, row.Option.Name), value);
            }
            Changed?.Invoke(proposed);
        }

        private sealed class TrialRow : INotifyPropertyChanged
        {
            private string _text;
            internal TrialRow(StyleParameterOption option, string text)
            {
                Option = option;
                Text = text ?? "";
            }

            internal StyleParameterOption Option { get; }
            public string Caption => $"{Option.GroupLabel} / {Option.Label}";
            public string Working => Option.Value.ToString("G10", CultureInfo.CurrentCulture);
            public event PropertyChangedEventHandler PropertyChanged;

            public string Text
            {
                get => _text;
                set
                {
                    if (_text == value)
                        return;
                    _text = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
                }
            }
        }
    }
}
