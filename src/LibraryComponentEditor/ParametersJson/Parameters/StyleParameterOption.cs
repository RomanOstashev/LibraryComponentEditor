using System.Globalization;

namespace LibraryComponentEditor.ParametersJson
{
    internal sealed class StyleParameterOption
    {
        internal StyleParameterOption(string group, string name, string groupLabel, string label, double value)
        {
            Group = group;
            Name = name;
            Value = value;
            GroupLabel = string.IsNullOrWhiteSpace(groupLabel) ? group : groupLabel;
            Label = string.IsNullOrWhiteSpace(label) ? name : label;
        }

        internal string Group { get; }
        internal string Name { get; }
        internal string Path => Group + "." + Name;
        internal double Value { get; }
        internal string GroupLabel { get; }
        internal string Label { get; }
        internal string GroupCaption => GroupLabel == Group ? Group : $"{GroupLabel} ({Group})";
        internal string Caption => $"{(Name == Label ? Label : $"{Label} ({Name})")} · {Value.ToString("G", CultureInfo.CurrentCulture)} мм";
    }
}
