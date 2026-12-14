using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class SizeTrialView : UserControl
    {
        private TrialRow[] _rows = Array.Empty<TrialRow>();
        private bool _updating;
        internal event Action<IReadOnlyDictionary<(string Group, string Name), double>> Changed;

        public SizeTrialView()
        {
            InitializeComponent();
            TrialFields.Items.GroupDescriptions.Add(new PropertyGroupDescription(nameof(TrialRow.Group)));
        }

        internal void Reset()
        {
            _updating = true;
            TrialEnabled.IsChecked = false;
            _rows = Array.Empty<TrialRow>();
            TrialFields.ItemsSource = _rows;
            TrialError.Text = "";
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
            TrialFields.ItemsSource = _rows;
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

        private void Publish()
        {
            if (_updating || TrialFields == null)
                return;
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
                if (!NumberInput.TryReadReal(row.Text, out double value))
                {
                    ShowError($"Введите число для «{row.Option.Path}».");
                    return;
                }
                proposed.Add((row.Option.Group, row.Option.Name), value);
            }
            Changed?.Invoke(proposed);
        }

        private sealed class TrialRow
        {
            internal TrialRow(StyleParameterOption option, string text)
            {
                Option = option;
                Text = text ?? "";
            }

            internal StyleParameterOption Option { get; }
            public string Group => Option.Group;
            public string GroupLabel => Option.GroupLabel;
            public string Caption => Option.Label;
            public string Working => Option.Value.ToString("G10", CultureInfo.CurrentCulture);
            public string Text { get; set; }
        }
    }
}
