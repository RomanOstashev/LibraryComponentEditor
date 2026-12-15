using System;
using System.Collections.Generic;
using System.Globalization;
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
        private readonly double _minimumParameterWidth;
        private ScrollViewer _trialViewport;
        internal event Action<IReadOnlyDictionary<(string Group, string Name), double>> Changed;

        public SizeTrialView()
        {
            InitializeComponent();
            _minimumParameterWidth = ParameterColumn.MinWidth;
            TrialFields.LayoutUpdated += (sender, args) => FitTrialColumns();
        }

        private void TrialScrollChanged(object sender, ScrollChangedEventArgs args)
        {
            if (!(args.OriginalSource is ScrollViewer viewport) || viewport.TemplatedParent != TrialFields)
                return;

            _trialViewport = viewport;
            FitTrialColumns();
        }

        private void FitTrialColumns()
        {
            if (!TrialFields.IsVisible || _trialViewport == null || _trialViewport.ViewportWidth <= 0)
                return;

            double otherColumns = TrialFields.Columns[1].ActualWidth + TrialFields.Columns[2].ActualWidth;
            double minimum = Math.Max(_minimumParameterWidth, _trialViewport.ViewportWidth - otherColumns);
            // Coerce the displayed width without replacing the width chosen with the resize handle.
            if (Math.Abs(ParameterColumn.MinWidth - minimum) > 0.01)
                ParameterColumn.MinWidth = minimum;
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
            public string Caption => $"{Option.GroupLabel} / {Option.Label}";
            public string Working => Option.Value.ToString("G10", CultureInfo.CurrentCulture);
            public string Text { get; set; }
        }
    }
}
