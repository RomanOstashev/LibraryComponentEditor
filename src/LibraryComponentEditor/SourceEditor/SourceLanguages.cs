using System.Windows;
using System.Xml;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace LibraryComponentEditor.SourceEditor
{
    internal static class SourceLanguages
    {
        internal static IHighlightingDefinition JsonHighlighting { get; } = Load("Json");
        internal static IHighlightingDefinition LuaHighlighting { get; } = Load("Lua");

        private static IHighlightingDefinition Load(string name)
        {
            var uri = new System.Uri($"/LibraryComponentEditor;component/SourceEditor/{name}.xshd", System.UriKind.Relative);
            using (var stream = Application.GetResourceStream(uri).Stream)
            using (var reader = XmlReader.Create(stream))
                return HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }
    }
}
