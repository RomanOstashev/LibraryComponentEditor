using System.Linq;
using System.Windows;
using System.Xml;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;

namespace LibraryComponentEditor.SourceEditor
{
    internal static class SourceLanguages
    {
        private static readonly LuaParseOptions Lua54 = new LuaParseOptions(LuaSyntaxOptions.Lua54);
        internal static IHighlightingDefinition JsonHighlighting { get; } = Load("Json");
        internal static IHighlightingDefinition LuaHighlighting { get; } = Load("Lua");

        private static IHighlightingDefinition Load(string name)
        {
            var uri = new System.Uri($"/LibraryComponentEditor;component/SourceEditor/{name}.xshd", System.UriKind.Relative);
            using (var stream = Application.GetResourceStream(uri).Stream)
            using (var reader = XmlReader.Create(stream))
                return HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }

        internal static string CheckLua(string text)
        {
            var problem = LuaSyntaxTree.ParseText(text, Lua54).GetDiagnostics()
                .FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            if (problem == null)
                return null;

            int line = problem.Location.GetLineSpan().StartLinePosition.Line + 1;
            return $"Строка {line}: {problem.GetMessage()}";
        }
    }
}
