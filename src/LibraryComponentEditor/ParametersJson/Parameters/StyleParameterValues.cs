using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace LibraryComponentEditor.ParametersJson
{
    internal sealed class StyleParameterValues
    {
        private readonly ILookup<string, XElement> _groups;
        private readonly string _diagnostic;
        private IReadOnlyList<StyleParameterOption> _lengthOptions;
        private IReadOnlyList<StyleParameterOption> _numericOptions;

        internal IEnumerable<(string Group, string Name, string Label)> CoreEnumOptions(string enumType)
        {
            if (_groups == null || !global::LibraryComponentEditor.ParameterValues.CoreEnums.TryGetValue(enumType, out var members))
                yield break;
            foreach (var group in _groups.Where(group => !string.IsNullOrEmpty(group.Key) && group.Count() == 1))
            {
                var parent = group.First();
                var entries = parent.Element("params")?.Elements("item") ?? Enumerable.Empty<XElement>();
                foreach (var entry in entries.GroupBy(item => (string)item.Element("name"), StringComparer.Ordinal))
                {
                    if (string.IsNullOrEmpty(entry.Key) || entry.Count() != 1)
                        continue;
                    var item = entry.First();
                    if ((string)item.Element("type") == "CoreEnum"
                        && (string)(item.Element("coreEnumType") ?? item.Element("CoreEnumType")) == enumType
                        && members.Contains((string)item.Element("default"), StringComparer.Ordinal))
                    {
                        string label = ((string)parent.Element("text") ?? group.Key) + " / " + ((string)item.Element("text") ?? entry.Key);
                        yield return (group.Key, entry.Key, label);
                    }
                }
            }
        }

        internal StyleParameterOption FindOption(string group, string name, bool allowAllNumeric = false) =>
            Options(allowAllNumeric).FirstOrDefault(option => option.Group == group && option.Name == name);

        internal IReadOnlyList<StyleParameterOption> Options(bool allowAllNumeric) => allowAllNumeric
            ? NumericOptions
            : _lengthOptions ?? (_lengthOptions = NumericOptions.Where(option => option.Type != "Angle").ToArray());

        internal IReadOnlyList<StyleParameterOption> NumericOptions =>
            _numericOptions ?? (_numericOptions = ReadNumericOptions().ToArray());

        private IEnumerable<StyleParameterOption> ReadNumericOptions()
        {
            if (_groups == null)
                yield break;
            foreach (var group in _groups.Where(group => !string.IsNullOrEmpty(group.Key) && group.Count() == 1))
            {
                var element = group.First();
                var entries = element.Element("params")?.Elements("item") ?? Enumerable.Empty<XElement>();
                foreach (var entry in entries)
                {
                    string name = (string)entry.Element("name");
                    if (!string.IsNullOrEmpty(name) && TryGet(group.Key, name, out double value, out string type, out _))
                        yield return new StyleParameterOption(group.Key, name,
                            (string)element.Element("text") ?? group.Key, (string)entry.Element("text") ?? name, value, type);
                }
            }
        }

        internal bool TryGetBinding(StyleParameterOption option, out double value) =>
            TryGet(option.Group, option.Name, out value, out string type, out _) && type == option.Type;

        private StyleParameterValues(ILookup<string, XElement> groups, string diagnostic)
        {
            _groups = groups;
            _diagnostic = diagnostic;
        }

        internal static StyleParameterValues Read(string json)
        {
            try
            {
                var groups = ParametersDocument.ReadSource(json).Element("styleParameters");
                return new StyleParameterValues((groups?.Elements("item") ?? Enumerable.Empty<XElement>())
                    .ToLookup(group => (string)group.Element("name"), StringComparer.Ordinal), null);
            }
            catch (Exception exception) when (Files.FileErrors.IsExpected(exception))
            {
                return new StyleParameterValues(null, "Не удалось прочитать параметры стиля. " + exception.Message);
            }
        }

        internal bool TryGet(string group, string name, out double value, out string type, out string error) =>
            TryGetValidatedParameter(group, name, out _, out value, out type, out error);

        private bool TryGetValidatedParameter(string group, string name, out XElement parameter, out double value,
            out string type, out string error)
        {
            parameter = null;
            value = 0;
            type = null;
            error = _diagnostic;
            if (error != null)
                return false;

            var groups = _groups[group].Take(2).ToArray();
            string path = $"«{group}.{name}»";
            if (groups.Length > 1)
            {
                error = $"Группа «{group}» неоднозначна в parameters.json.";
                return false;
            }

            var entries = groups.FirstOrDefault()?.Element("params")?.Elements("item")
                .Where(entry => (string)entry.Element("name") == name).Take(2).ToArray();
            if (entries?.Length != 1)
            {
                error = entries?.Length > 1 ? $"Параметр {path} неоднозначен." : $"Параметр {path} отсутствует.";
                return false;
            }

            parameter = entries[0];
            type = (string)parameter.Element("type");
            if (!ParameterValues.IsNumeric(type))
            {
                error = $"Параметр {path} должен быть числовым.";
                return false;
            }

            if (type == "Integer" && TryReadInteger(parameter.Element("default"), out long integer)
                && (!NumericValue.TryGetExactInteger(integer, out long roundTrip) || roundTrip != integer))
            {
                error = $"Целое значение параметра {path} нельзя точно представить в 3D-предпросмотре.";
                return false;
            }

            if (!TryReadNumber(parameter.Element("default"), type, out value))
            {
                error = $"У параметра {path} нет корректного числового значения по умолчанию.";
                return false;
            }

            if (!InRange(parameter, type, value))
            {
                error = $"Проверьте диапазон и значение по умолчанию параметра {path}.";
                return false;
            }

            return true;
        }

        internal bool IsTrialValueValid(StyleParameterOption option, double value)
        {
            if (!NumericValue.IsFinite(value)
                || !TryGetValidatedParameter(option.Group, option.Name, out var parameter, out _, out string type, out _))
                return false;
            return type == "Integer"
                ? NumericValue.TryGetExactInteger(value, out long integer) && InIntegerRange(parameter.Element("min"), parameter.Element("max"), integer)
                : InDoubleRange(parameter.Element("min"), parameter.Element("max"), type, value);
        }

        private static bool InRange(XElement parameter, string type, double value)
        {
            var min = parameter.Element("min");
            var max = parameter.Element("max");
            if (type == "Integer")
            {
                // Keep comparisons exact for JSON integers beyond the precision of double.
                var integer = long.Parse(parameter.Element("default").Value, CultureInfo.InvariantCulture);
                return InIntegerRange(min, max, integer);
            }

            return InDoubleRange(min, max, type, value);
        }

        private static bool InIntegerRange(XElement min, XElement max, long integer) =>
            (min == null || TryReadInteger(min, out long lower) && integer >= lower)
            && (max == null || TryReadInteger(max, out long upper) && integer <= upper);

        private static bool InDoubleRange(XElement min, XElement max, string type, double value) =>
            (min == null || TryReadNumber(min, type, out double lower) && value >= lower)
                && (max == null || TryReadNumber(max, type, out double upper) && value <= upper);

        private static bool TryReadInteger(XElement element, out long value)
        {
            value = 0;
            return (string)element?.Attribute("type") == "number"
                && long.TryParse(element.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryReadNumber(XElement element, string type, out double value)
        {
            value = 0;
            if (type == "Integer")
            {
                bool valid = TryReadInteger(element, out long integer);
                value = integer;
                return valid;
            }

            return (string)element?.Attribute("type") == "number"
                && double.TryParse(element.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && NumericValue.IsFinite(value);
        }
    }
}
