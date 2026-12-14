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
            Caption = $"{groupLabel} / {label} ({Path}) · {value.ToString("G", CultureInfo.CurrentCulture)} мм";
        }

        internal string Group { get; }
        internal string Name { get; }
        internal string Path => Group + "." + Name;
        internal double Value { get; }
        internal string Caption { get; }
    }
}
