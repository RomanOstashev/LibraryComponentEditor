using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public sealed class FormulaInput : TextBox
    {
        private FormulaColorLayer _colors;
        private DraftField _field;

        public FormulaInput()
        {
            Loaded += (sender, args) => ObserveField(DataContext as DraftField);
            Unloaded += (sender, args) => ObserveField(null);
            DataContextChanged += (sender, args) => ObserveField(args.NewValue as DraftField);
            AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((sender, args) => _colors?.InvalidateVisual()));
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            _colors = GetTemplateChild("PART_Colors") as FormulaColorLayer;
            if (_colors != null)
                _colors.Input = this;
            ObserveField(DataContext as DraftField);
        }

        protected override void OnTextChanged(TextChangedEventArgs args)
        {
            base.OnTextChanged(args);
            RefreshColors();
        }

        private void ObserveField(DraftField field)
        {
            if (_field != null)
                _field.PropertyChanged -= FieldChanged;
            _field = field;
            if (_field != null)
                _field.PropertyChanged += FieldChanged;
            RefreshColors();
        }

        private void FieldChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(DraftField.ParameterChoices))
                RefreshColors();
        }

        private void RefreshColors()
        {
            string text = Text;
            var matches = _colors != null && _field != null && text.TrimStart().StartsWith("=", StringComparison.Ordinal)
                && !SystemParameters.HighContrast
                ? ParameterFormula.For(_field.ParameterChoices).ReferencesIn(text).ToArray()
                : Array.Empty<(int Start, int Length, StyleParameterOption Option)>();

            _colors?.Update(text, matches);
            if (matches.Length != 0)
                SetCurrentValue(ForegroundProperty, Brushes.Transparent);
            else
                ClearValue(ForegroundProperty);
        }
    }

    public sealed class FormulaColorLayer : FrameworkElement
    {
        private static readonly Brush[] Palette =
        {
            Brushes.DarkBlue, Brushes.DarkGreen, Brushes.DarkMagenta, Brushes.Firebrick,
            Brushes.Teal, Brushes.SaddleBrown, Brushes.DarkSlateBlue, Brushes.DarkCyan
        };

        private static readonly int FirstColor = (Guid.NewGuid().GetHashCode() & int.MaxValue) % Palette.Length;
        private string _text;
        private (int Start, int Length, StyleParameterOption Option)[] _matches = Array.Empty<(int, int, StyleParameterOption)>();

        internal FormulaInput Input { get; set; }

        internal void Update(string text, (int Start, int Length, StyleParameterOption Option)[] matches)
        {
            _text = text;
            _matches = matches;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            if (_matches.Length == 0)
                return;
            var origin = Input.GetRectFromCharacterIndex(0);
            if (origin.IsEmpty)
                return;

            var glyph = Input.TryFindResource("Renga.WPF.Styles.Brush.Glyph") as Brush ?? SystemColors.ControlTextBrush;
            var typeface = new Typeface(Input.FontFamily, Input.FontStyle, Input.FontWeight, Input.FontStretch);
            var text = new FormattedText(_text, CultureInfo.CurrentCulture, Input.FlowDirection, typeface,
                Input.FontSize, glyph, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var colors = new Dictionary<StyleParameterOption, Brush>();
            foreach (var match in _matches)
            {
                if (!colors.TryGetValue(match.Option, out Brush color))
                {
                    color = Palette[(FirstColor + colors.Count) % Palette.Length];
                    colors.Add(match.Option, color);
                }
                text.SetForegroundBrush(color, match.Start, match.Length);
            }

            double left = Input.Padding.Left;
            drawing.PushClip(new RectangleGeometry(new Rect(left, 0,
                Math.Max(0, ActualWidth - left - Input.Padding.Right), ActualHeight)));
            drawing.DrawText(text, new Point(origin.X, origin.Y + (origin.Height - text.Height) / 2));
            drawing.Pop();
        }
    }
}
