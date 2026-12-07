using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;

namespace LibraryComponentEditor.SourceEditor
{
    internal static class LuaDiagnostics
    {
        private static readonly string PluginDirectory = Path.GetDirectoryName(typeof(LuaDiagnostics).Assembly.Location);
        private const string MicrosoftToken = "b03f5f7f11d50a3a";

        internal static string Check(string text)
        {
            // The .NET Framework plug-in is loaded into the host's AppDomain. Its DLL configuration
            // cannot redirect references from NuGet dependencies, so scope the redirects to parsing.
            AppDomain.CurrentDomain.AssemblyResolve += ResolveParserDependency;
            try
            {
                return Parse(text);
            }
            catch (Exception error) when (error.GetBaseException() is FileNotFoundException
                || error.GetBaseException() is FileLoadException || error.GetBaseException() is BadImageFormatException)
            {
                return "Не удалось проверить синтаксис Lua. " + error.GetBaseException().Message;
            }
            finally
            {
                AppDomain.CurrentDomain.AssemblyResolve -= ResolveParserDependency;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string Parse(string text)
        {
            var options = new LuaParseOptions(LuaSyntaxOptions.Lua54);
            var problem = LuaSyntaxTree.ParseText(text, options).GetDiagnostics()
                .FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            if (problem == null)
                return null;

            int line = problem.Location.GetLineSpan().StartLinePosition.Line + 1;
            return $"Строка {line}: {problem.GetMessage()}";
        }

        private static Assembly ResolveParserDependency(object sender, ResolveEventArgs args)
        {
            Assembly requester = args.RequestingAssembly;
            if (requester == null || requester.IsDynamic ||
                !string.Equals(Path.GetDirectoryName(requester.Location), PluginDirectory, StringComparison.OrdinalIgnoreCase))
                return null;

            var requested = new AssemblyName(args.Name);
            Version bundledVersion;
            switch (requested.Name)
            {
                case "System.Runtime.CompilerServices.Unsafe":
                    bundledVersion = new Version(6, 0, 0, 0);
                    break;
                case "System.Memory":
                    bundledVersion = new Version(4, 0, 1, 2);
                    break;
                default:
                    return null;
            }

            if (requested.Version >= bundledVersion || !HasMicrosoftToken(requested))
                return null;
            string path = Path.Combine(PluginDirectory, requested.Name + ".dll");
            if (!File.Exists(path))
                return null;

            var bundled = AssemblyName.GetAssemblyName(path);
            return bundled.Name == requested.Name && bundled.Version == bundledVersion && HasMicrosoftToken(bundled)
                ? Assembly.LoadFrom(path)
                : null;
        }

        private static bool HasMicrosoftToken(AssemblyName name)
        {
            var token = name.GetPublicKeyToken();
            return token != null && string.Equals(BitConverter.ToString(token).Replace("-", ""),
                MicrosoftToken, StringComparison.OrdinalIgnoreCase);
        }
    }
}
