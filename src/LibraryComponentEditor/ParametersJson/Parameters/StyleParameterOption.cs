using System.Globalization;

namespace LibraryComponentEditor.ParametersJson
{
    internal sealed class StyleParameterOption
    {
        internal StyleParameterOption(string group, string name, string groupLabel, string label, double value, string type)
        {
            Group = group;
            Name = name;
            Value = value;
            Type = type;
            GroupLabel = string.IsNullOrWhiteSpace(groupLabel) ? group : groupLabel;
            Label = string.IsNullOrWhiteSpace(label) ? name : label;
        }

        internal string Group { get; }
        internal string Name { get; }
        internal string Path => Group + "." + Name;
        internal string Type { get; }
        internal double Value { get; }
        internal string GroupLabel { get; }
        internal string Label { get; }
        internal string GroupCaption => GroupLabel == Group ? Group : $"{GroupLabel} ({Group})";
        public string ChoiceName => Name == Label ? Label : $"{Label} ({Name})";
        internal string FormatValue(string realFormat) =>
            Type == "Integer" && NumericValue.TryGetExactInteger(Value, out long integer)
                ? integer.ToString(CultureInfo.CurrentCulture)
                : Value.ToString(realFormat, CultureInfo.CurrentCulture);
        public string ChoiceValue => FormatValue("G") + ParameterValues.UnitSuffix(Type);
        public string ChoiceHint => Path;
    }
}
