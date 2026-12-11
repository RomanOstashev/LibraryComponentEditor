using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed class DraftField
    {
        private readonly string _initialText;

        public DraftField(string label, double initial, bool positive)
        {
            Label = label;
            Text = _initialText = initial.ToString("R", CultureInfo.InvariantCulture);
            Positive = positive;
        }

        public string Label { get; }
        public string Text { get; set; }
        internal bool HasChanges => Text != _initialText;
        private bool Positive { get; }

        internal bool TryRead(out double value)
        {
            return NumberInput.TryReadReal(Text, out value) && (!Positive || value > 0);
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

        internal MeshGeometry3D BuildPreview(out string error) => BuildPreview(out _, out error);

        internal MeshGeometry3D BuildPreview(out double[] values, out string error)
        {
            values = new double[Fields.Count];
            for (int i = 0; i < Fields.Count; i++)
            {
                if (Fields[i].TryRead(out values[i]))
                    continue;

                error = $"Проверьте значение поля «{Fields[i].Label}».";
                return null;
            }

            var geometry = _createPreview(values);
            error = geometry == null ? "Габариты выходят за допустимый диапазон." : "";
            return geometry;
        }
    }
}
