using System;
using System.IO;
using System.Linq;
using System.Text;
using LibraryComponentEditor.ConstructionTree.Lua;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.LuaParser
{
    internal static class Program
    {
        private static readonly LuaParseOptions Options = new LuaParseOptions(LuaSyntaxOptions.Lua54);

        private static void Main()
        {
            using (var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8))
            using (var output = new StreamWriter(Console.OpenStandardOutput(), Encoding.ASCII) { AutoFlush = true })
            {
                // Each request and response occupies one line even when the source contains newlines.
                string request;
                while ((request = input.ReadLine()) != null)
                {
                    string source = Encoding.UTF8.GetString(Convert.FromBase64String(request));
                    output.WriteLine(Convert.ToBase64String(Analyze(source).Serialize()));
                }
            }
        }

        private static LuaAnalysis Analyze(string text)
        {
            var tree = LuaSyntaxTree.ParseText(text, Options);
            var problem = tree.GetDiagnostics()
                .FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            if (problem == null)
                return new LuaConstructionReader(text).Read((CompilationUnitSyntax)tree.GetRoot());

            int line = problem.Location.GetLineSpan().StartLinePosition.Line + 1;
            return LuaAnalysis.FromError($"Строка {line}: {problem.GetMessage()}");
        }
    }
}
