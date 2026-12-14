using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public sealed class FormulaInput : TextBox
    {
        private FormulaColors _colors;
        private AdornerLayer _layer;
        private DraftField _field;

        public FormulaInput()
        {
            Loaded += (sender, args) => AttachColors();
            Unloaded += (sender, args) => DetachColors();
            DataContextChanged += (sender, args) => ObserveField();
            AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((sender, args) => _colors?.InvalidateVisual()));
        }

        protected override void OnTextChanged(TextChangedEventArgs args)
        {
            base.OnTextChanged(args);
            RefreshColors();
        }

        private void AttachColors()
        {
            _layer = AdornerLayer.GetAdornerLayer(this);
            if (_layer != null)
            {
                _colors = new FormulaColors(this);
                _layer.Add(_colors);
            }
            ObserveField();
        }

        private void DetachColors()
        {
            if (_colors != null)
                _layer.Remove(_colors);
            _colors = null;
            _layer = null;
            ClearValue(ForegroundProperty);
            ObserveField();
        }

        private void ObserveField()
        {
            if (_field != null)
                _field.PropertyChanged -= FieldChanged;
            _field = _colors == null ? null : DataContext as DraftField;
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
            if (_colors == null)
                return;
            var matches = _field != null && Text.TrimStart().StartsWith("=", StringComparison.Ordinal)
                && !SystemParameters.HighContrast
                ? ParameterFormula.For(_field.ParameterChoices).ReferencesIn(Text).ToArray()
                : Array.Empty<(int Start, int Length, StyleParameterOption Option)>();

            _colors.Update(matches);
            if (matches.Length != 0)
                SetCurrentValue(ForegroundProperty, Brushes.Transparent);
            else
                ClearValue(ForegroundProperty);
        }

        private sealed class FormulaColors : Adorner
        {
            private static readonly Brush[] Palette =
            {
                Brushes.DarkBlue, Brushes.DarkGreen, Brushes.DarkMagenta, Brushes.Firebrick,
                Brushes.Teal, Brushes.SaddleBrown, Brushes.DarkSlateBlue, Brushes.DarkCyan
            };

            private readonly FormulaInput _input;
            private static readonly int FirstColor = (Guid.NewGuid().GetHashCode() & int.MaxValue) % Palette.Length;
            private (int Start, int Length, StyleParameterOption Option)[] _matches = Array.Empty<(int, int, StyleParameterOption)>();

            internal FormulaColors(FormulaInput input) : base(input)
            {
                _input = input;
                IsHitTestVisible = false;
            }

            internal void Update((int Start, int Length, StyleParameterOption Option)[] matches)
            {
                _matches = matches;
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext drawing)
            {
                if (_matches.Length == 0)
                    return;
                var origin = _input.GetRectFromCharacterIndex(0);
                if (origin.IsEmpty)
                    return;

                var glyph = _input.TryFindResource("Renga.WPF.Styles.Brush.Glyph") as Brush ?? SystemColors.ControlTextBrush;
                var typeface = new Typeface(_input.FontFamily, _input.FontStyle, _input.FontWeight, _input.FontStretch);
                var text = new FormattedText(_input.Text, CultureInfo.CurrentCulture, _input.FlowDirection, typeface,
                    _input.FontSize, glyph, VisualTreeHelper.GetDpi(this).PixelsPerDip);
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

                double left = _input.Padding.Left;
                drawing.PushClip(new RectangleGeometry(new Rect(left, 0,
                    Math.Max(0, ActualWidth - left - _input.Padding.Right), ActualHeight)));
                drawing.DrawText(text, new Point(origin.X, origin.Y + (origin.Height - text.Height) / 2));
                drawing.Pop();
            }
        }
    }
}
