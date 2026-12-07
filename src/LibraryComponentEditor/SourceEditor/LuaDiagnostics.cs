using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Remoting;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;

namespace LibraryComponentEditor.SourceEditor
{
    internal sealed class LuaDiagnostics : IDisposable
    {
        private static readonly string AssemblyPath = typeof(LuaDiagnostics).Assembly.Location;
        private AppDomain _domain;

        internal string Check(string text)
        {
            try
            {
                if (_domain == null)
                    _domain = OpenParserDomain();

                // Renga can load the plug-in into a different assembly context. Keep the
                // parser instance in its own domain and marshal only the source and result.
                _domain.CreateInstanceFrom(AssemblyPath, typeof(LuaParser).FullName, ignoreCase: false,
                    bindingAttr: BindingFlags.Public | BindingFlags.Instance, binder: null, args: new object[] { text },
                    culture: null, activationAttributes: null);
                return (string)_domain.GetData(LuaParser.ResultKey);
            }
            catch (Exception error) when (IsParserUnavailable(error.GetBaseException()))
            {
                Dispose();
                return "Не удалось проверить синтаксис Lua. " + error.GetBaseException().Message;
            }
        }

        private static bool IsParserUnavailable(Exception error)
        {
            return error is FileNotFoundException || error is FileLoadException || error is BadImageFormatException
                || error is InvalidCastException || error is RemotingException || error is AppDomainUnloadedException;
        }

        private static AppDomain OpenParserDomain()
        {
            // The plug-in's DLL configuration cannot control assembly binding in the Renga AppDomain.
            string directory = Path.GetDirectoryName(AssemblyPath);
            var setup = new AppDomainSetup
            {
                ApplicationBase = directory,
                ConfigurationFile = Path.Combine(directory, "LuaDiagnostics.config"),
                LoaderOptimization = LoaderOptimization.SingleDomain
            };

            return AppDomain.CreateDomain("LCE Lua diagnostics", null, setup);
        }

        public void Dispose()
        {
            var domain = _domain;
            _domain = null;
            if (domain != null)
                AppDomain.Unload(domain);
        }
    }

    // Activated by AppDomain.CreateInstanceFrom; the object handle stays wrapped.
    public sealed class LuaParser
    {
        internal const string ResultKey = "LCE.LuaDiagnostic";
        private static readonly LuaParseOptions Options = new LuaParseOptions(LuaSyntaxOptions.Lua54);

        public LuaParser(string text)
        {
            AppDomain.CurrentDomain.SetData(ResultKey, GetDiagnostic(text));
        }

        private static string GetDiagnostic(string text)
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
