using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed class DraftField : INotifyPropertyChanged
    {
        private readonly string _initialText;
        private double _resolvedValue;
        private StyleParameterOption _savedParameter;
        private readonly string _savedFormula;
        private readonly bool _readOnly;
        private readonly bool _bindable;

        public DraftField(string label, double initial, bool positive, bool readOnly, bool bindable, StyleParameterOption savedParameter, string savedFormula)
        {
            Label = label;
            _resolvedValue = initial;
            _savedParameter = savedParameter;
            _savedFormula = savedFormula;
            Text = _initialText = savedParameter?.Label ?? savedFormula ?? initial.ToString("R", CultureInfo.InvariantCulture);
            Positive = positive;
            _readOnly = readOnly;
            _bindable = bindable;
        }

        public string Label { get; }
        public bool IsReadOnly => _readOnly || Parameter != null || Formula != null;
        public bool CanEditExpression => _bindable;
        public bool HasFormula => Formula != null || _savedFormula != null;
        public bool CanFreeze => _bindable && IsReadOnly;
        public string FormulaResult => HasFormula ? $"{_resolvedValue.ToString("G10", CultureInfo.CurrentCulture)} мм" : "";
        internal string Formula { get; private set; }
        public bool HasParameter => Parameter != null || _savedParameter != null;
        public string ParameterPath => (Parameter ?? _savedParameter)?.Path;
        internal StyleParameterOption Parameter { get; private set; }
        internal IReadOnlyList<StyleParameterOption> ParameterChoices { get; private set; } = Array.Empty<StyleParameterOption>();
        public event PropertyChangedEventHandler PropertyChanged;
        public string Text { get; set; }
        internal bool HasChanges => Parameter != null || Formula != null || (!_readOnly && Text != _initialText);
        private bool Positive { get; }

        internal void SetParameterChoices(IReadOnlyList<StyleParameterOption> choices)
        {
            ParameterChoices = _bindable ? (Positive ? choices.Where(option => option.Value > 0).ToArray() : choices)
                : Array.Empty<StyleParameterOption>();
        }

        internal StyleParameterOption FindParameterChoice(StyleParameterOption choice) =>
            ParameterChoices.FirstOrDefault(option => option.Group == choice.Group && option.Name == choice.Name);

        internal void ChooseParameter(StyleParameterOption choice)
        {
            Parameter = choice;
            Formula = null;
            UpdateExpression();
        }

        internal void ChooseFormula(string formula, double value)
        {
            Parameter = null;
            Formula = formula;
            _resolvedValue = value;
            UpdateExpression();
        }

        internal void FreezeDraft(double value)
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
            Notify(nameof(FormulaResult));
        }

        private void UpdateExpression()
        {
            Notify(nameof(IsReadOnly));
            Notify(nameof(HasFormula));
            Notify(nameof(CanFreeze));
            Notify(nameof(HasParameter));
            Notify(nameof(ParameterPath));
            ShowReadOnlyText();
        }

        internal void RefreshReadOnlyValue(StyleParameterValues parameters, double? existing, StyleParameterOption savedParameter)
        {
            if (Parameter != null)
                Parameter = parameters?.FindLengthOption(Parameter.Group, Parameter.Name) ?? Parameter;
            else if (_readOnly && existing.HasValue)
            {
                _resolvedValue = existing.Value;
                _savedParameter = savedParameter;
            }
            if (IsReadOnly)
                ShowReadOnlyText();
        }

        private void ShowReadOnlyText()
        {
            string text = (Parameter ?? _savedParameter)?.Label ?? Formula ?? _savedFormula
                ?? _resolvedValue.ToString("R", CultureInfo.InvariantCulture);
            if (Text != text)
            {
                Text = text;
                Notify(nameof(Text));
            }
            Notify(nameof(FormulaResult));
        }

        private void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

        internal bool TryRead(StyleParameterValues parameters, out double value)
        {
            value = _resolvedValue;
            if (Parameter != null && parameters?.TryGetLength(Parameter.Group, Parameter.Name, out value) != true)
                return false;
            if (!IsReadOnly && !NumberInput.TryReadReal(Text, out value))
                return false;
            return !Positive || value > 0;
        }
    }

    internal sealed class ConstructionDraft
    {
        private readonly Func<double[], MeshGeometry3D> _createPreview;

        public ConstructionDraft(string sourceText, Guid? targetId,
            Func<double[], MeshGeometry3D> createPreview, params DraftField[] fields)
        {
            SourceText = sourceText;
            TargetId = targetId;
            Fields = Array.AsReadOnly(fields);
            _createPreview = createPreview;
        }

        internal string SourceText { get; }
        internal Guid? TargetId { get; }
        public IReadOnlyList<DraftField> Fields { get; }
        internal bool HasChanges => Fields.Any(field => field.HasChanges);

        internal void KeepLiteralEdits(ConstructionDraft previous, int boundIndex)
        {
            for (int i = 0; i < Fields.Count; i++)
                if (i != boundIndex && !Fields[i].IsReadOnly && previous.Fields[i].HasChanges)
                    Fields[i].Text = previous.Fields[i].Text;
        }

        internal StyleParameterOption[] ParameterBindings => Fields.Select(field => field.Parameter).ToArray();

        internal string[] Formulas => Fields.Select(field => field.Formula).ToArray();

        internal MeshGeometry3D BuildPreview(double[] values) => _createPreview(values);

        internal bool TryReadValues(StyleParameterValues parameters, out double[] values, out string error, int omit = -1)
        {
            values = new double[Fields.Count];
            for (int i = 0; i < Fields.Count; i++)
            {
                if (i == omit)
                {
                    values[i] = 1;
                    continue;
                }
                if (Fields[i].TryRead(parameters, out values[i]))
                    continue;

                var field = Fields[i];
                error = field.Parameter == null ? $"Проверьте значение поля «{field.Label}»."
                    : $"Параметр «{field.ParameterPath}» недоступен или его значение не подходит для поля «{field.Label}».";
                return false;
            }

            error = null;
            return true;
        }
    }
}
