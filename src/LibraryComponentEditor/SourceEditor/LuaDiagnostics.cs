using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Remoting;
using System.Threading;
using System.Threading.Tasks;
using LibraryComponentEditor.ConstructionTree.Lua;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.SourceEditor
{
    internal sealed class LuaDiagnostics : IDisposable
    {
        private static readonly string AssemblyPath = typeof(LuaDiagnostics).Assembly.Location;
        private AppDomain _domain;
        private string _lastText;
        private LuaAnalysis _lastAnalysis;

        internal string Check(string text) => Analyze(text).Diagnostic;

        internal LuaAnalysis Analyze(string text)
        {
            if (_lastAnalysis != null && text == _lastText)
                return _lastAnalysis;

            try
            {
                byte[] result = null;
                RunParserWork(() => result = AnalyzeInParserDomain(text)).GetAwaiter().GetResult();
                _lastAnalysis = LuaAnalysis.Deserialize(result);
                _lastText = text;
                return _lastAnalysis;
            }
            catch (Exception error) when (IsParserUnavailable(error.GetBaseException()))
            {
                Dispose();
                return LuaAnalysis.FromError("Не удалось проверить синтаксис Lua. " + error.GetBaseException().Message);
            }
        }

        private byte[] AnalyzeInParserDomain(string text)
        {
            if (_domain == null)
                _domain = OpenParserDomain();

            // Renga loads the plug-in in its own binding context. Marshal only source and result.
            _domain.CreateInstanceFrom(AssemblyPath, typeof(LuaParser).FullName, ignoreCase: false,
                bindingAttr: BindingFlags.Public | BindingFlags.Instance, binder: null, args: new object[] { text },
                culture: null, activationAttributes: null);
            return (byte[])_domain.GetData(LuaParser.ResultKey);
        }

        private static Task RunParserWork(Action action)
        {
            // Do not carry the host's dispatcher context across the parser-domain boundary.
            if (ExecutionContext.IsFlowSuppressed())
                return Task.Run(action);
            using (ExecutionContext.SuppressFlow())
                return Task.Run(action);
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
            _lastText = null;
            _lastAnalysis = null;
            var domain = _domain;
            _domain = null;
            if (domain != null && !Environment.HasShutdownStarted && !AppDomain.CurrentDomain.IsFinalizingForUnload())
                RunParserWork(() => AppDomain.Unload(domain)).GetAwaiter().GetResult();
        }
    }

    // Activated by AppDomain.CreateInstanceFrom; the object handle stays wrapped.
    public sealed class LuaParser
    {
        internal const string ResultKey = "LCE.LuaDiagnostic";
        private static readonly LuaParseOptions Options = new LuaParseOptions(LuaSyntaxOptions.Lua54);

        public LuaParser(string text)
        {
            AppDomain.CurrentDomain.SetData(ResultKey, Analyze(text).Serialize());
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
