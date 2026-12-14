using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class FormulaWindow : Window
    {
        private readonly Func<string, (double? Value, string Error)> _evaluate;
        private readonly DispatcherTimer _evaluation = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };

        internal FormulaWindow(string field, string expression, Func<string, (double? Value, string Error)> evaluate)
        {
            _evaluate = evaluate;
            InitializeComponent();
            Title = $"Формула · {field}";
            ExpressionInput.Text = expression;
            _evaluation.Tick += (sender, args) => Evaluate();
            Closed += (sender, args) => _evaluation.Stop();
            Evaluate();
        }

        internal string Expression => ExpressionInput.Text.Trim();
        internal double Value { get; private set; }

        private void ExpressionChanged(object sender, TextChangedEventArgs args)
        {
            if (SaveButton == null)
                return;
            SaveButton.IsEnabled = false;
            _evaluation.Stop();
            _evaluation.Start();
        }

        private bool Evaluate()
        {
            _evaluation.Stop();
            (double? Value, string Error) result = Expression.Length > 0 ? _evaluate(Expression) : (null, "Введите выражение.");
            SaveButton.IsEnabled = result.Item1.HasValue;
            Value = result.Item1.GetValueOrDefault();
            FormulaFeedback.Text = result.Item1.HasValue
                ? $"{Value.ToString("G10", CultureInfo.CurrentCulture)} мм" : result.Item2;
            return SaveButton.IsEnabled;
        }

        private void Save(object sender, RoutedEventArgs args)
        {
            if (Evaluate())
                DialogResult = true;
        }
    }
}
