using System;
using System.IO;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;

namespace LibraryComponentEditor.SourceEditor
{
    internal sealed class LuaDiagnostics : IDisposable
    {
        private AppDomain _domain;
        private LuaParser _parser;

        internal string Check(string text)
        {
            try
            {
                if (_parser == null)
                    OpenParser();

                return _parser.Check(text);
            }
            catch (Exception error) when (error.GetBaseException() is FileNotFoundException
                || error.GetBaseException() is FileLoadException || error.GetBaseException() is BadImageFormatException)
            {
                return "Не удалось проверить синтаксис Lua. " + error.GetBaseException().Message;
            }
        }

        private void OpenParser()
        {
            // The plug-in's DLL configuration cannot control assembly binding in the Renga AppDomain.
            string assemblyPath = typeof(LuaDiagnostics).Assembly.Location;
            string directory = Path.GetDirectoryName(assemblyPath);
            var setup = new AppDomainSetup
            {
                ApplicationBase = directory,
                ConfigurationFile = Path.Combine(directory, "LuaDiagnostics.config"),
                LoaderOptimization = LoaderOptimization.SingleDomain
            };

            _domain = AppDomain.CreateDomain("LCE Lua diagnostics", null, setup);
            try
            {
                _parser = (LuaParser)_domain.CreateInstanceFromAndUnwrap(assemblyPath, typeof(LuaParser).FullName);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            _parser = null;
            if (_domain != null)
            {
                AppDomain.Unload(_domain);
                _domain = null;
            }
        }
    }

    // Only the source text and diagnostic message cross the AppDomain boundary.
    public sealed class LuaParser : MarshalByRefObject
    {
        private static readonly LuaParseOptions Options = new LuaParseOptions(LuaSyntaxOptions.Lua54);

        public override object InitializeLifetimeService() => null;

        public string Check(string text)
        {
            var problem = LuaSyntaxTree.ParseText(text, Options).GetDiagnostics()
                .FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            if (problem == null)
                return null;

            int line = problem.Location.GetLineSpan().StartLinePosition.Line + 1;
            return $"Строка {line}: {problem.GetMessage()}";
        }
    }
}
