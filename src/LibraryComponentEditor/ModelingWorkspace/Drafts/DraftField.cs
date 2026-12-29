using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed class DraftField : INotifyPropertyChanged
    {
        private readonly string _initialText;
        private double _resolvedValue;
        private StyleParameterOption _savedParameter;
        private string _savedFormula;
        private string _formulaText;
        private string _text;
        private readonly bool _readOnly;
        private readonly bool _bindable;
        private readonly string _unit;

        public DraftField(string label, double initial, double defaultValue, bool positive, bool readOnly, bool bindable, StyleParameterOption savedParameter, string savedFormula, string unit = "мм", string initialExpression = null)
        {
            Label = label;
            WrapLabel = initialExpression != null;
            _resolvedValue = initial;
            _savedParameter = savedParameter;
            _savedFormula = savedFormula;
            DefaultValue = defaultValue;
            Text = _initialText = initialExpression == null
                ? (savedParameter == null
                    ? (savedFormula == null ? initial.ToString("R", CultureInfo.InvariantCulture) : "=" + savedFormula)
                    : "=" + savedParameter.Path)
                : NumberInput.TryReadReal(initialExpression, out _) ? initialExpression : "=" + initialExpression;
            Positive = positive;
            _readOnly = readOnly;
            _bindable = bindable;
            _unit = unit;
        }

        public string Label { get; private set; }
        public bool IsBaseSelector => false;
        public bool IsPlacementSelector => false;
        public int SelectedIndex => -1;

        // A new cylindrical draft can switch bases before being saved; preserve
        // typed text, formulas, bindings and resolved values without sharing events.
        internal DraftField WithLabel(string label)
        {
            var copy = (DraftField)MemberwiseClone();
            copy.Label = label;
            copy.PropertyChanged = null;
            return copy;
        }
        public bool WrapLabel { get; }
        public bool IsReadOnly => _readOnly && !HasLiteralOverride || Parameter != null || Formula != null;
        public bool CanEditExpression => _bindable;
        private StyleParameterOption DisplayedParameter => Parameter ??
            (Formula == null && !HasLiteralOverride ? _savedParameter : null);
        private string DisplayedFormula => Formula != null ? _formulaText :
            Parameter == null && !HasLiteralOverride ? _savedFormula : null;
        public bool HasFormula => DisplayedFormula != null;
        public bool IsInputReadOnly => _readOnly && !_bindable;
        internal double DefaultValue { get; }
        public string ValueHint => HasFormula ? (_resolvedValue.ToString("G10", CultureInfo.CurrentCulture) + " " + _unit).TrimEnd()
            : HasParameter ? "" : _unit;
        internal string Formula { get; private set; }
        public bool HasParameter => DisplayedParameter != null;
        public string ParameterPath => DisplayedParameter?.Path;
        public string InputToolTip => CanEditExpression && ParameterChoices.Count != 0
            ? (ParameterPath == null ? "" : ParameterPath + Environment.NewLine) + "Выбрать параметр (Ctrl+Пробел)"
            : ParameterPath;
        internal StyleParameterOption Parameter { get; private set; }
        internal IReadOnlyList<StyleParameterOption> ParameterChoices { get; private set; } = Array.Empty<StyleParameterOption>();
        public event PropertyChangedEventHandler PropertyChanged;
        public string Text
        {
            get => _text;
            set
            {
                if (_text == value)
                    return;
                _text = value;
                Notify(nameof(Text));
            }
        }
        internal bool HasChanges => HasLiteralOverride || Parameter != null || Formula != null || (!_readOnly && Text != _initialText);
        internal bool AcceptsValue(double value) => !Positive || value > 0;

        internal bool AcceptsUnit(StyleParameterOption option) =>
            option.Type != "Length" && option.Type != "Angle" || ParameterValues.Unit(option.Type) == _unit;
        private bool Positive { get; }

        internal void SetParameterChoices(StyleParameterValues parameters, bool allowAllNumeric = false, bool refreshDisplay = true)
        {
            ParameterChoices = _bindable && parameters != null ? parameters.Options(allowAllNumeric || _unit != "мм") : Array.Empty<StyleParameterOption>();
            Notify(nameof(ParameterChoices));
            RefreshReadOnlyText(refreshDisplay);
        }

        internal void ChooseParameter(StyleParameterOption choice)
        {
            HasLiteralOverride = false;
            Parameter = choice;
            Formula = null;
            UpdateExpression();
        }

        internal void ChooseFormula(string formula, string display, double value)
        {
            HasLiteralOverride = false;
            Parameter = null;
            Formula = formula;
            _formulaText = display;
            _resolvedValue = value;
            UpdateExpression();
        }

        // Deferred edits stay in the draft even when replacing a saved expression.
        // The flag distinguishes a deliberate literal replacement from a value
        // merely equal to the evaluated expression.
        internal bool HasLiteralOverride { get; private set; }

        internal void SetDeferredLiteral(double value)
        {
            if (_readOnly)
            {
                HasLiteralOverride = true;
                _savedFormula = null;
                _savedParameter = null;
            }
            SetLiteral(value);
        }

        internal void SetLiteral(double value)
        {
            Parameter = null;
            Formula = null;
            _resolvedValue = value;
            UpdateExpression();
        }

        internal void SetCalculatedValue(double value)
        {
            if (Formula == null)
                return;
            _resolvedValue = value;
            Notify(nameof(ValueHint));
        }

        private void UpdateExpression()
        {
            Notify(nameof(IsReadOnly));
            Notify(nameof(HasFormula));
            Notify(nameof(HasParameter));
            Notify(nameof(ParameterPath));
            Notify(nameof(InputToolTip));
            ShowReadOnlyText();
        }

        internal void RefreshReadOnlyValue(StyleParameterValues parameters, double? existing, StyleParameterOption savedParameter, string savedFormula,
            bool refreshDisplay = true)
        {
            if (Parameter != null)
                Parameter = parameters?.FindOption(Parameter.Group, Parameter.Name, _unit != "мм") ?? Parameter;
            else if (_readOnly && !HasLiteralOverride && existing.HasValue)
            {
                _resolvedValue = existing.Value;
                _savedParameter = savedParameter;
                _savedFormula = savedFormula;
            }
            RefreshReadOnlyText(refreshDisplay);
        }

        private void RefreshReadOnlyText(bool refreshDisplay)
        {
            Notify(nameof(InputToolTip));
            if (refreshDisplay && IsReadOnly)
                ShowReadOnlyText();
            else
                Notify(nameof(ValueHint));
        }

        private void ShowReadOnlyText()
        {
            var parameter = DisplayedParameter;
            string formula = DisplayedFormula;
            Text = parameter != null
                ? "=" + ParameterFormula.DisplayPath(parameter, ParameterChoices)
                : formula != null ? "=" + formula : _resolvedValue.ToString("R", CultureInfo.InvariantCulture);
            Notify(nameof(ValueHint));
        }

        private void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

        internal bool TryRead(StyleParameterValues parameters, out double value)
        {
            value = _resolvedValue;
            if (Parameter != null && parameters?.TryGetBinding(Parameter, out value) != true)
                return false;
            if (!IsReadOnly && !NumberInput.TryReadReal(Text, out value))
                return false;
            return AcceptsValue(value);
        }
    }
}
