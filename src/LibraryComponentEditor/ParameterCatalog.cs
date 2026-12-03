using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LibraryComponentEditor
{
    internal sealed class ParameterEntry
    {
        internal ParameterEntry(XElement json) { Json = json; }

        internal XElement Json { get; }
        public string Name => (string)Json.Element("name");
        public string Text => (string)Json.Element("text");
    }

    internal sealed class ParameterCatalog
    {
        private readonly XElement _groups;
        private static readonly StringComparer NameComparer = StringComparer.OrdinalIgnoreCase;
        private const string CopySuffix = @" \([1-9][0-9]*\)";

        internal ParameterCatalog(XElement document)
        {
            _groups = GetArray(document, "styleParameters");
        }

        internal IEnumerable<ParameterEntry> Groups => Entries(_groups);

        internal static IEnumerable<ParameterEntry> Parameters(ParameterEntry group)
        {
            return Entries(group?.Json.Element("params"));
        }

        private static IEnumerable<ParameterEntry> Entries(XElement array)
        {
            return array == null ? Enumerable.Empty<ParameterEntry>()
                : array.Elements("item").Select(item => new ParameterEntry(item));
        }

        internal static bool IsValidName(string name)
        {
            return name != null && Regex.IsMatch(name, @"\A[A-Za-z][A-Za-z0-9_]*(?:" + CopySuffix + @")?\z");
        }

        internal HashSet<string> UsedNames(bool groups, ParameterEntry except = null)
        {
            var entries = groups ? Groups : Groups.SelectMany(Parameters);
            return new HashSet<string>(entries.Where(entry => entry.Json != except?.Json)
                .Select(entry => entry.Name), NameComparer);
        }

        // A null parent addresses the groups array. Otherwise the command addresses that group's params.
        internal ParameterEntry Save(ParameterEntry parent, ParameterEntry original, XElement draft)
        {
            var array = ArrayFor(parent);
            var current = original == null ? null : FindUnchanged(array, original);
            var entry = new ParameterEntry(draft);
            if (!IsValidName(entry.Name) || UsedNames(parent == null, current).Contains(entry.Name))
                throw new IOException("Имя недопустимо или уже используется в этом шаблоне.");
            if (current == null)
                array.Add(draft);
            else
                current.Json.ReplaceWith(draft);
            return entry;
        }

        internal ParameterEntry Duplicate(ParameterEntry parent, ParameterEntry original)
        {
            var array = ArrayFor(parent);
            var copy = new ParameterEntry(new XElement(FindUnchanged(array, original).Json));
            AssignCopyName(copy, UsedNames(parent == null));
            if (parent == null)
            {
                var parameterNames = UsedNames(false);
                foreach (var child in Parameters(copy))
                    AssignCopyName(child, parameterNames);
            }
            array.Add(copy.Json);
            return copy;
        }

        internal void Delete(ParameterEntry parent, ParameterEntry original)
        {
            FindUnchanged(ArrayFor(parent), original).Json.Remove();
        }

        private static void AssignCopyName(ParameterEntry entry, HashSet<string> used)
        {
            if (string.IsNullOrEmpty(entry.Name))
                throw new IOException("В parameters.json найдена запись без имени.");
            string stem = Regex.Replace(entry.Name, CopySuffix + @"\z", "");
            for (int n = 2; ; n++)
            {
                string candidate = stem + " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
                if (used.Add(candidate))
                {
                    StyleTemplateFiles.SetField(entry.Json, "name", candidate);
                    return;
                }
            }
        }

        private XElement ArrayFor(ParameterEntry parent)
        {
            if (parent == null)
                return _groups;
            var group = Groups.FirstOrDefault(entry => entry.Name == parent.Name);
            if (group == null)
                throw new IOException("Выбранная группа была переименована или удалена.");
            return GetArray(group.Json, "params");
        }

        private static XElement GetArray(XElement owner, string key)
        {
            var array = owner.Element(key);
            if (array == null)
            {
                array = new XElement(key, new XAttribute("type", "array"));
                owner.Add(array);
            }
            if ((string)array.Attribute("type") != "array")
                throw new IOException($"Ожидался массив {key} в parameters.json.");
            return array;
        }

        private static ParameterEntry FindUnchanged(XElement array, ParameterEntry original)
        {
            var current = Entries(array).FirstOrDefault(entry => entry.Name == original.Name);
            if (current == null || !XNode.DeepEquals(current.Json, original.Json))
                throw new IOException("Запись в parameters.json изменилась. Выберите её заново.");
            return current;
        }
    }
}
