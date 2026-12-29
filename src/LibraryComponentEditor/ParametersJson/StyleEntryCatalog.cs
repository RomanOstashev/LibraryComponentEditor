using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.ParametersJson
{
    internal enum StyleEntryKind
    {
        ParameterGroups,
        Ports
    }

    internal sealed class StyleEntryCatalog
    {
        private readonly XElement _root;
        private readonly StyleEntryKind _kind;
        private StyleEntryCatalog(XElement document, StyleEntryKind kind)
        {
            _kind = kind;
            _root = GetArray(document, kind == StyleEntryKind.Ports ? "ports" : "styleParameters");
        }

        internal static StyleEntryCatalog Load(string path, StyleEntryKind kind)
        {
            return new StyleEntryCatalog(ParametersDocument.Read(path), kind);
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
            string path, StyleEntryKind kind, Func<StyleEntryCatalog, StyleEntry> change, Action<string, string> committed,
            TemplateScriptEdit script = null)
        {
            return ParametersDocument.Update(path, document =>
            {
                var catalog = new StyleEntryCatalog(document, kind);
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

        internal HashSet<string> UsedNames(StyleEntry parent, StyleEntry except = null)
        {
            var entries = parent == null ? RootEntries : RootEntries.Where(group => group.Name == parent.Name).SelectMany(Parameters);
            return new HashSet<string>(entries.Where(entry => entry.Json != except?.Json)
                .Select(entry => entry.Name), StringComparer.Ordinal);
        }

        // A null parent addresses the top-level array. Otherwise the command addresses the group's params.
        internal StyleEntry Save(StyleEntry parent, StyleEntry original, XElement draft)
        {
            var array = ArrayFor(parent);
            var current = original == null ? null : FindUnchanged(array, original);
            var entry = new StyleEntry(draft);
            bool validName = _kind == StyleEntryKind.Ports ? StyleEntryNames.IsValidPortName(entry.Name)
                : StyleEntryNames.IsValidIdentifier(entry.Name) || entry.Name != null && entry.Name == current?.Name;
            if (!validName)
                throw new IOException(StyleEntryNames.InvalidNameMessage);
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
            StyleEntryNames.AssignCopyName(copy, _kind, UsedNames(parent));
            array.Add(copy.Json);
            return copy;
        }

        internal void Delete(StyleEntry parent, StyleEntry original)
        {
            FindUnchanged(ArrayFor(parent), original).Json.Remove();
        }

        private XElement ArrayFor(StyleEntry parent)
        {
            if (parent == null)
                return _root;
            var group = FindUnique(RootEntries, parent.Name);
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
            var current = FindUnique(Entries(array), original.Name);
            if (current == null || !SameJson(current.Json, original.Json))
                throw new IOException("Запись в parameters.json изменилась. Выберите её заново.");
            return current;
        }

        private static StyleEntry FindUnique(IEnumerable<StyleEntry> entries, string name)
        {
            var matches = entries.Where(entry => entry.Name == name).Take(2).ToArray();
            if (matches.Length > 1)
                throw new IOException($"В parameters.json найдено несколько записей с именем «{name}». Исправьте повторяющиеся имена в исходнике.");
            return matches.FirstOrDefault();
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
