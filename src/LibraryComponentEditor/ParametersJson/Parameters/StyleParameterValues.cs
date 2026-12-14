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
        private Dictionary<(string Group, string Name), StyleParameterOption> _optionsByName;

        internal StyleParameterOption FindLengthOption(string group, string name)
        {
            if (_optionsByName == null)
                _optionsByName = LengthOptions.ToDictionary(option => (option.Group, option.Name));
            return _optionsByName.TryGetValue((group, name), out var result) ? result : null;
        }

        internal IReadOnlyList<StyleParameterOption> LengthOptions =>
            _lengthOptions ?? (_lengthOptions = NumericOptions.Where(option => option.Type != "Angle").ToArray());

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

        internal bool TryGetLength(string group, string name, out double value) =>
            TryGet(group, name, out value, out string type, out _) && type != "Angle";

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

        internal bool TryGet(string group, string name, out double value, out string type, out string error)
        {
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

            var parameter = entries[0];
            type = (string)parameter.Element("type");
            if (!ParameterValues.IsNumeric(type))
            {
                error = $"Параметр {path} должен быть числовым.";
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
            if (double.IsNaN(value) || double.IsInfinity(value)
                || !TryGet(option.Group, option.Name, out _, out string type, out _))
                return false;
            var parameter = _groups[option.Group].Single().Element("params").Elements("item")
                .Single(entry => (string)entry.Element("name") == option.Name);
            var min = parameter.Element("min");
            var max = parameter.Element("max");
            return (type != "Integer" || value >= long.MinValue && value < 9223372036854775808d && Math.Truncate(value) == value)
                && (min == null || TryReadNumber(min, type, out double lower) && value >= lower)
                && (max == null || TryReadNumber(max, type, out double upper) && value <= upper);
        }

        private static bool InRange(XElement parameter, string type, double value)
        {
            var min = parameter.Element("min");
            var max = parameter.Element("max");
            if (type == "Integer")
            {
                // Keep comparisons exact for JSON integers beyond the precision of double.
                var integer = long.Parse(parameter.Element("default").Value, CultureInfo.InvariantCulture);
                return (min == null || TryReadInteger(min, out long lower) && integer >= lower)
                    && (max == null || TryReadInteger(max, out long upper) && integer <= upper);
            }

            return (min == null || TryReadNumber(min, type, out double lowerBound) && value >= lowerBound)
                && (max == null || TryReadNumber(max, type, out double upperBound) && value <= upperBound);
        }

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
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
