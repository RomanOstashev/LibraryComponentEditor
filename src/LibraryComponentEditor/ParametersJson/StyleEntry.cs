using System.Xml.Linq;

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
}
