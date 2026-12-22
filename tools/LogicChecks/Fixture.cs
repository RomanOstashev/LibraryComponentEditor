using System;
using System.IO;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private sealed class Fixture : IDisposable
        {
            private readonly string _directory = Path.Combine(Path.GetTempPath(), "LCE-logic-" + Guid.NewGuid().ToString("N"));
            internal LuaDiagnostics Parser { get; } = new LuaDiagnostics();
            internal StyleTemplate Template { get; private set; }

            internal Fixture(string lua, string parameters = "parameters.json")
            {
                Directory.CreateDirectory(_directory);
                try
                {
                    string fixtures = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures");
                    File.Copy(Path.Combine(fixtures, parameters), Path.Combine(_directory, "parameters.json"));
                    File.Copy(Path.Combine(fixtures, lua), Path.Combine(_directory, "script.lua"));
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            internal LuaConstructionDocument Open()
            {
                Template = StyleTemplateFiles.Load(_directory);
                var document = new LuaConstructionDocument(Parser);
                document.SetParameterValues(StyleParameterValues.Read(Template.Parameters));
                document.Refresh(Template.Script, Parser.Analyze(Template.Script));
                Check(document.IsCurrent(Template.Script), "Could not reopen the fixture: " + document.Status);
                return document;
            }

            internal LuaConstructionDocument SaveScriptAndReopen(string source, string updated)
            {
                AtomicFile.ReplaceText(Template.ScriptPath, source, updated);
                return Open();
            }

            public void Dispose()
            {
                Parser.Dispose();
                Directory.Delete(_directory, recursive: true);
            }
        }
    }
}
