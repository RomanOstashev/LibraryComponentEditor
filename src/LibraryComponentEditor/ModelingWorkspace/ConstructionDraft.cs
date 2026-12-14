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
        private string _initialText;
        private readonly bool _readOnly;
        private readonly bool _bindable;

        public DraftField(string label, double initial, bool positive, bool readOnly, bool bindable)
        {
            Label = label;
            Text = _initialText = initial.ToString("R", CultureInfo.InvariantCulture);
            Positive = positive;
            _readOnly = readOnly;
            _bindable = bindable;
        }

        public string Label { get; }
        public bool IsReadOnly => _readOnly || Parameter != null;
        public bool CanBindParameter => ParameterChoices.Count > 0;
        public string ParameterPath => Parameter?.Path;
        internal StyleParameterOption Parameter { get; private set; }
        internal IReadOnlyList<StyleParameterOption> ParameterChoices { get; private set; } = Array.Empty<StyleParameterOption>();
        public event PropertyChangedEventHandler PropertyChanged;
        public string Text { get; set; }
        internal bool HasChanges => Parameter != null || Text != _initialText;
        private bool Positive { get; }

        internal void SetParameterChoices(IReadOnlyList<StyleParameterOption> choices)
        {
            ParameterChoices = _bindable ? (Positive ? choices.Where(option => option.Value > 0).ToArray() : choices)
                : Array.Empty<StyleParameterOption>();
            Notify(nameof(CanBindParameter));
        }

        internal bool TryChooseParameter(StyleParameterOption choice)
        {
            var current = ParameterChoices.FirstOrDefault(option => option.Group == choice.Group && option.Name == choice.Name);
            if (current == null)
                return false;

            Parameter = current;
            Notify(nameof(IsReadOnly));
            Notify(nameof(ParameterPath));
            ShowResolvedValue(current.Value);
            return true;
        }

        internal void RefreshReadOnlyValue(StyleParameterValues parameters, double? existing)
        {
            if (Parameter != null)
            {
                ShowResolvedValue(TryRead(parameters, out double value) ? (double?)value : null);
            }
            else if (_readOnly && existing.HasValue)
            {
                _initialText = existing.Value.ToString("R", CultureInfo.InvariantCulture);
                ShowResolvedValue(existing);
            }
        }

        private void ShowResolvedValue(double? value)
        {
            string text = value?.ToString("R", CultureInfo.InvariantCulture) ?? "—";
            if (Text == text)
                return;
            Text = text;
            Notify(nameof(Text));
        }

        private void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

        internal bool TryRead(StyleParameterValues parameters, out double value)
        {
            value = 0;
            bool valid = Parameter == null ? NumberInput.TryReadReal(Text, out value)
                : parameters?.TryGetLength(Parameter.Group, Parameter.Name, out value) == true;
            return valid && (!Positive || value > 0);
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

        internal StyleParameterOption[] ParameterBindings => Fields.Select(field => field.Parameter).ToArray();

        internal MeshGeometry3D BuildPreview(StyleParameterValues parameters, out string error) =>
            BuildPreview(parameters, out _, out error);

        internal MeshGeometry3D BuildPreview(StyleParameterValues parameters, out double[] values, out string error)
        {
            values = new double[Fields.Count];
            for (int i = 0; i < Fields.Count; i++)
            {
                if (Fields[i].TryRead(parameters, out values[i]))
                    continue;

                var field = Fields[i];
                error = field.Parameter == null ? $"Проверьте значение поля «{field.Label}»."
                    : $"Параметр «{field.ParameterPath}» недоступен или его значение не подходит для поля «{field.Label}».";
                return null;
            }

            var geometry = _createPreview(values);
            error = geometry == null ? "Габариты выходят за допустимый диапазон." : "";
            return geometry;
        }
    }
}
