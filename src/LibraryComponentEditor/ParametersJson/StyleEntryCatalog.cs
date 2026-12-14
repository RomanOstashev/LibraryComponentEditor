using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.ParametersJson
{
    internal sealed class StyleEntry
    {
        internal StyleEntry(XElement json) { Json = json; }

        internal XElement Json { get; }
        public string Name => (string)Json.Element("name");
        public string Text => (string)Json.Element("text");

        internal static XElement CreateDraft(StyleEntry original, string name, string text)
        {
            var draft = original == null ? new XElement("item", new XAttribute("type", "object")) : new XElement(original.Json);
            ParametersDocument.SetField(draft, "name", name);
            ParametersDocument.SetField(draft, "text", text.Trim());
            return draft;
        }
    }

    internal sealed class StyleEntryCatalog
    {
        private readonly XElement _root;
        private readonly bool _ports;
        internal const string InvalidNameMessage =
            "Начните имя с латинской буквы. Затем можно использовать латинские буквы, цифры и подчёркивание.";
        private const string Identifier = @"[A-Za-z][A-Za-z0-9_]*";
        private const string LegacyCopyNumber = @"\([1-9][0-9]*\)";

        private StyleEntryCatalog(XElement document, bool ports)
        {
            _ports = ports;
            _root = GetArray(document, ports ? "ports" : "styleParameters");
        }

        internal static StyleEntryCatalog Load(string path, bool ports = false)
        {
            return new StyleEntryCatalog(ParametersDocument.Read(path), ports);
        }

        internal static void ValidateArrays(XElement document)
        {
            var groups = FindArray(document, "styleParameters");
            if (groups != null)
            {
                foreach (var group in groups.Elements("item"))
                    FindArray(group, "params");
            }
            FindArray(document, "ports");
        }

        internal static (StyleEntryCatalog Catalog, StyleEntry Changed) Update(
            string path, bool ports, Func<StyleEntryCatalog, StyleEntry> change, Action<string, string> committed,
            TemplateScriptEdit script = null)
        {
            return ParametersDocument.Update(path, document =>
            {
                var catalog = new StyleEntryCatalog(document, ports);
                return (catalog, change(catalog));
            }, committed, script);
        }

        internal IEnumerable<StyleEntry> RootEntries => Entries(_root);

        internal static IEnumerable<StyleEntry> Parameters(StyleEntry group)
        {
            return Entries(group?.Json.Element("params"));
        }

        private static IEnumerable<StyleEntry> Entries(XElement array)
        {
            return array == null ? Enumerable.Empty<StyleEntry>()
                : array.Elements("item").Select(item => new StyleEntry(item));
        }

        internal static bool IsValidName(string name)
        {
            return name != null && Regex.IsMatch(name, @"\A" + Identifier + "(?:" + LegacyCopyNumber + @")?\z");
        }

        internal static bool IsValidIdentifier(string name)
        {
            return name != null && Regex.IsMatch(name, @"\A" + Identifier + @"\z");
        }

        internal HashSet<string> UsedNames(StyleEntry parent, StyleEntry except = null)
        {
            var entries = parent == null ? RootEntries : Parameters(RootEntries.FirstOrDefault(group => group.Name == parent.Name));
            return new HashSet<string>(entries.Where(entry => entry.Json != except?.Json)
                .Select(entry => entry.Name), StringComparer.Ordinal);
        }

        // A null parent addresses the top-level array. Otherwise the command addresses the group's params.
        internal StyleEntry Save(StyleEntry parent, StyleEntry original, XElement draft)
        {
            var array = ArrayFor(parent);
            var current = original == null ? null : FindUnchanged(array, original);
            var entry = new StyleEntry(draft);
            bool validName = _ports ? IsValidName(entry.Name)
                : IsValidIdentifier(entry.Name) || entry.Name != null && entry.Name == current?.Name;
            if (!validName)
                throw new IOException(InvalidNameMessage);
            if (Entries(array).Any(other => other.Json != current?.Json && other.Name == entry.Name))
                throw new IOException(parent == null ? "Такое имя уже используется в этом шаблоне."
                    : "Такое имя уже используется в этой группе.");
            if (current == null)
                array.Add(draft);
            else
                current.Json.ReplaceWith(draft);
            return entry;
        }

        internal StyleEntry Duplicate(StyleEntry parent, StyleEntry original)
        {
            var array = ArrayFor(parent);
            var copy = new StyleEntry(new XElement(FindUnchanged(array, original).Json));
            AssignCopyName(copy, UsedNames(parent));
            array.Add(copy.Json);
            return copy;
        }

        internal void Delete(StyleEntry parent, StyleEntry original)
        {
            FindUnchanged(ArrayFor(parent), original).Json.Remove();
        }

        private void AssignCopyName(StyleEntry entry, HashSet<string> used)
        {
            if (string.IsNullOrEmpty(entry.Name))
                throw new IOException("В parameters.json найдена запись без имени.");
            // Older templates may contain numbered copies with parentheses.
            Match previous = Regex.Match(entry.Name, _ports ? @" ?" + LegacyCopyNumber + @"\z"
                : @"(?: ?\([1-9][0-9]*\)|_[1-9][0-9]*)\z");
            string stem = previous.Success ? entry.Name.Substring(0, previous.Index) : entry.Name;
            string label = entry.Text ?? "";
            string previousLabelSuffix = previous.Value.StartsWith("_", StringComparison.Ordinal)
                ? previous.Value : " " + previous.Value.TrimStart();
            if (previous.Success && label.EndsWith(previousLabelSuffix, StringComparison.Ordinal))
                label = label.Substring(0, label.Length - previousLabelSuffix.Length);

            for (int n = 1; ; n++)
            {
                string number = n.ToString(CultureInfo.InvariantCulture);
                string suffix = _ports ? "(" + number + ")" : "_" + number;
                if (used.Add(stem + suffix))
                {
                    ParametersDocument.SetField(entry.Json, "name", stem + suffix);
                    ParametersDocument.SetField(entry.Json, "text", label + (_ports ? " " : "") + suffix);
                    return;
                }
            }
        }

        private XElement ArrayFor(StyleEntry parent)
        {
            if (parent == null)
                return _root;
            var group = RootEntries.FirstOrDefault(entry => entry.Name == parent.Name);
            if (group == null)
                throw new IOException("Выбранная группа была переименована или удалена.");
            return GetArray(group.Json, "params");
        }

        private static XElement GetArray(XElement owner, string key)
        {
            var array = FindArray(owner, key);
            if (array == null)
            {
                array = new XElement(key, new XAttribute("type", "array"));
                owner.Add(array);
            }
            return array;
        }

        private static XElement FindArray(XElement owner, string key)
        {
            var array = owner.Element(key);
            if (array != null && (string)array.Attribute("type") != "array")
                throw new IOException($"Ожидался массив {key} в parameters.json.");
            return array;
        }

        private static StyleEntry FindUnchanged(XElement array, StyleEntry original)
        {
            var current = Entries(array).FirstOrDefault(entry => entry.Name == original.Name);
            if (current == null || !SameJson(current.Json, original.Json))
                throw new IOException("Запись в parameters.json изменилась. Выберите её заново.");
            return current;
        }

        private static bool SameJson(XElement first, XElement second)
        {
            if (XNode.DeepEquals(first, second))
                return true;

            // JSON arrays and objects can round-trip with a different XML empty-element representation.
            return XNode.DeepEquals(NormalizeEmptyElements(first), NormalizeEmptyElements(second));
        }

        private static XElement NormalizeEmptyElements(XElement element)
        {
            var copy = new XElement(element);
            foreach (var empty in copy.DescendantsAndSelf().Where(node => node.IsEmpty))
                empty.Value = "";
            return copy;
        }
    }
}
