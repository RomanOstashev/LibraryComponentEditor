using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Media.Media3D;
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

        public DraftField(string label, double initial, double defaultValue, bool positive, bool readOnly, bool bindable, StyleParameterOption savedParameter, string savedFormula, string unit = "мм")
        {
            Label = label;
            _resolvedValue = initial;
            _savedParameter = savedParameter;
            _savedFormula = savedFormula;
            DefaultValue = defaultValue;
            Text = _initialText = savedParameter == null
                ? (savedFormula == null ? initial.ToString("R", CultureInfo.InvariantCulture) : "=" + savedFormula)
                : "=" + savedParameter.Path;
            Positive = positive;
            _readOnly = readOnly;
            _bindable = bindable;
            _unit = unit;
        }

        public string Label { get; }
        public bool IsReadOnly => _readOnly || Parameter != null || Formula != null;
        public bool CanEditExpression => _bindable;
        public bool HasFormula => Formula != null || _savedFormula != null;
        public bool IsInputReadOnly => _readOnly && !_bindable;
        internal double DefaultValue { get; }
        public string ValueHint => HasFormula ? (_resolvedValue.ToString("G10", CultureInfo.CurrentCulture) + " " + _unit).TrimEnd()
            : HasParameter ? "" : _unit;
        internal string Formula { get; private set; }
        public bool HasParameter => Parameter != null || _savedParameter != null;
        public string ParameterPath => (Parameter ?? _savedParameter)?.Path;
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
        internal bool HasChanges => Parameter != null || Formula != null || (!_readOnly && Text != _initialText);
        internal bool AcceptsValue(double value) => !Positive || value > 0;

        internal bool AcceptsUnit(StyleParameterOption option) =>
            option.Type != "Length" && option.Type != "Angle" || ParameterValues.Unit(option.Type) == _unit;
        private bool Positive { get; }

        internal void SetParameterChoices(StyleParameterValues parameters)
        {
            ParameterChoices = _bindable && parameters != null ? parameters.Options(_unit != "мм") : Array.Empty<StyleParameterOption>();
            Notify(nameof(ParameterChoices));
            if (IsReadOnly)
                ShowReadOnlyText();
        }

        internal void ChooseParameter(StyleParameterOption choice)
        {
            Parameter = choice;
            Formula = null;
            UpdateExpression();
        }

        internal void ChooseFormula(string formula, string display, double value)
        {
            Parameter = null;
            Formula = formula;
            _formulaText = display;
            _resolvedValue = value;
            UpdateExpression();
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
            ShowReadOnlyText();
        }

        internal void RefreshReadOnlyValue(StyleParameterValues parameters, double? existing, StyleParameterOption savedParameter, string savedFormula)
        {
            if (Parameter != null)
                Parameter = parameters?.FindOption(Parameter.Group, Parameter.Name, _unit != "мм") ?? Parameter;
            else if (_readOnly && existing.HasValue)
            {
                _resolvedValue = existing.Value;
                _savedParameter = savedParameter;
                _savedFormula = savedFormula;
            }
            if (IsReadOnly)
                ShowReadOnlyText();
        }

        private void ShowReadOnlyText()
        {
            var parameter = Parameter ?? _savedParameter;
            string formula = Formula != null ? _formulaText : _savedFormula;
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

    internal sealed class ConstructionDraft
    {
        public ConstructionDraft(string sourceText, string operation, Guid? targetId, Guid? inputId, params DraftField[] fields)
        {
            SourceText = sourceText;
            TargetId = targetId;
            InputId = inputId;
            Fields = Array.AsReadOnly(fields);
            Operation = operation;
        }

        internal string SourceText { get; }
        internal string Operation { get; }
        internal Guid? TargetId { get; }
        internal Guid? InputId { get; }
        public bool IsRotation => Operation == LuaPrimitiveSignatures.RotateOperation;
        internal bool IsPrimitive => LuaPrimitiveSignatures.HasEditablePlacement(Operation);
        internal bool IsTransform => LuaPrimitiveSignatures.IsTransform(Operation);
        internal bool IsClone => Operation == LuaPrimitiveSignatures.CloneOperation;
        public string Header => ActionHeader(Operation);
        internal static string ActionHeader(string operation) =>
            operation == LuaPrimitiveSignatures.RotateOperation ? "Поворот"
            : operation == LuaPrimitiveSignatures.ShiftOperation ? "Перемещение"
            : operation == LuaPrimitiveSignatures.CloneOperation ? "Копия тела" : "Параметры тела";
        public IReadOnlyList<DraftField> Fields { get; }
        internal bool HasChanges => Fields.Any(field => field.HasChanges);
        internal int OriginIndex => Fields.Count - 3;

        internal void KeepLiteralEdits(ConstructionDraft previous, int editedIndex, int editedCount)
        {
            for (int i = 0; i < Fields.Count; i++)
                if ((i < editedIndex || i >= editedIndex + editedCount)
                    && !Fields[i].IsReadOnly && previous.Fields[i].HasChanges)
                    Fields[i].Text = previous.Fields[i].Text;
        }

        internal StyleParameterOption[] ParameterBindings => Fields.Select(field => field.Parameter).ToArray();

        internal string[] Formulas => Fields.Select(field => field.Formula).ToArray();

        internal bool TryReadValues(StyleParameterValues parameters, out double[] values, out string error, int omit = -1, Point3D? origin = null)
        {
            values = new double[Fields.Count];
            int fieldCount = origin.HasValue ? OriginIndex : Fields.Count;
            for (int i = 0; i < fieldCount; i++)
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

            if (origin.HasValue)
                SetOrigin(values, origin.Value);
            error = null;
            return true;
        }

        internal static void SetOrigin(double[] values, Point3D point)
        {
            int index = values.Length - 3;
            values[index] = point.X;
            values[index + 1] = point.Y;
            values[index + 2] = point.Z;
        }
    }
}
