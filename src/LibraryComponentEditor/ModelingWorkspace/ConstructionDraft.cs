using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed class DraftField
    {
        public DraftField(string label, double initial, bool positive)
        {
            Label = label;
            Text = initial.ToString("G", CultureInfo.CurrentCulture);
            Positive = positive;
        }

        public string Label { get; }
        public string Text { get; set; }
        private bool Positive { get; }

        internal bool TryRead(out double value)
        {
            return double.TryParse(Text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
                && !double.IsNaN(value) && !double.IsInfinity(value)
                && (!Positive || value > 0);
        }
    }

    internal sealed class ConstructionDraft
    {
        private readonly Func<double[], GeometryModel3D> _createPreview;

        public ConstructionDraft(string title, string sourceText, Guid? targetId,
            Func<double[], GeometryModel3D> createPreview, params DraftField[] fields)
        {
            Title = title;
            SourceText = sourceText;
            TargetId = targetId;
            Fields = Array.AsReadOnly(fields);
            _createPreview = createPreview;
        }

        public string Title { get; }
        internal string SourceText { get; }
        internal Guid? TargetId { get; }
        public IReadOnlyList<DraftField> Fields { get; }

        internal GeometryModel3D BuildPreview(out string error) => BuildPreview(out _, out error);

        internal GeometryModel3D BuildPreview(out double[] values, out string error)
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
