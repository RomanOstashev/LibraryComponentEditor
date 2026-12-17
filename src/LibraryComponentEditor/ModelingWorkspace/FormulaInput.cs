using System;
using System.Collections.Generic;
using System.ComponentModel;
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
        private static readonly Brush[] Palette =
        {
            Swatch(0xA61C00), Swatch(0xCC0000), Swatch(0xE69138), Swatch(0xF1C232), Swatch(0x6AA84F),
            Swatch(0x45818E), Swatch(0x3C78D8), Swatch(0x3D85C6), Swatch(0x674EA7), Swatch(0xA64D79)
        };

        private DraftField _field;

        public FormulaInput()
        {
            Loaded += (sender, args) => ObserveField(DataContext as DraftField);
            Unloaded += (sender, args) => ObserveField(null);
            DataContextChanged += (sender, args) => ObserveField(args.NewValue as DraftField);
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
            if (_field == null || !text.TrimStart().StartsWith("=", StringComparison.Ordinal)
                || SystemParameters.HighContrast)
            {
                ClearValue(TextElement.TextEffectsProperty);
                return;
            }

            // Effects color the native text runs, so caret, selection, and scrolling share their layout.
            var effects = new TextEffectCollection();
            var colors = new Dictionary<StyleParameterOption, Brush>();
            foreach (var match in ParameterFormula.For(_field.ParameterChoices).ReferencesIn(text))
            {
                if (!colors.TryGetValue(match.Option, out Brush color))
                {
                    color = Palette[colors.Count % Palette.Length];
                    colors.Add(match.Option, color);
                }
                effects.Add(new TextEffect(null, color, null, match.Start, match.Length));
            }

            if (effects.Count == 0)
                ClearValue(TextElement.TextEffectsProperty);
            else
            {
                effects.Freeze();
                SetValue(TextElement.TextEffectsProperty, effects);
            }
        }

        private static Brush Swatch(int rgb)
        {
            var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            brush.Freeze();
            return brush;
        }
    }
}
