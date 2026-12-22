using System;
using System.IO;
using System.Threading;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.Stdl
{
    internal sealed class RstBuilderResult
    {
        internal RstBuilderResult(int exitCode, string output, string errors, string exportedPath = null, string geometryWarning = null,
            string builderVersion = null)
        {
            ExitCode = exitCode;
            Output = output;
            Errors = errors;
            ExportedPath = exportedPath;
            GeometryWarning = geometryWarning;
            BuilderVersion = builderVersion;
        }

        internal int ExitCode { get; }
        internal string Output { get; }
        internal string Errors { get; }
        internal string ExportedPath { get; }
        internal string GeometryWarning { get; }
        internal string BuilderVersion { get; }
    }

    internal static class RstBuilderRunner
    {
        internal const string StdlVersion = "4.4";
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

        internal static RstBuilderResult Execute(string builder, string parametersPath, string scriptPath,
            CancellationToken cancellation, string outputPath = null, bool replaceExisting = false)
        {
            using (var verified = RstBuilderCompatibility.OpenVerified(builder, cancellation))
            {
                var result = ExecuteVerified(verified.Path, parametersPath, scriptPath, cancellation, outputPath, replaceExisting);
                return new RstBuilderResult(result.ExitCode, result.Output, result.Errors, result.ExportedPath,
                    result.GeometryWarning, verified.Version);
            }
        }

        private static RstBuilderResult ExecuteVerified(string builder, string parametersPath, string scriptPath,
            CancellationToken cancellation, string outputPath, bool replaceExisting)
        {
            cancellation.ThrowIfCancellationRequested();
            string scratch = Path.Combine(Path.GetTempPath(), "LCE-stdl-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            try
            {
                string json = Path.Combine(scratch, "parameters.json");
                string lua = Path.Combine(scratch, "script.lua");

                // RstBuilder receives the saved bytes, not any editor buffer or re-encoded string.
                // Keep both sources stable during copying; subsequent edits do not affect the run.
                AtomicFile.CopySavedPair(parametersPath, scriptPath, json, lua);
                cancellation.ThrowIfCancellationRequested();

                return outputPath == null ? Run(builder, json, lua, cancellation) :
                    Export(builder, json, lua, outputPath, replaceExisting, cancellation);
            }
            finally
            {
                DeleteScratch(scratch);
            }
        }

        private static RstBuilderResult Export(string builder, string json, string lua, string outputPath,
            bool replaceExisting, CancellationToken cancellation)
        {
            // Stage on the destination volume; never let the builder overwrite an earlier export.
            outputPath = Path.GetFullPath(outputPath);
            if (!string.Equals(Path.GetExtension(outputPath), ".rst", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Укажите файл с расширением .rst.");
            string folder = Path.GetDirectoryName(outputPath);
            string staging = Path.Combine(folder, ".lce-rst-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
                string staged = Path.Combine(staging, Path.GetFileName(outputPath));
                var result = Run(builder, json, lua, cancellation, staged);
                if (result.ExitCode != 0)
                    return result;
                if (!File.Exists(staged) || new FileInfo(staged).Length == 0)
                    throw new IOException("Сборщик не создал новый файл RST.");
                cancellation.ThrowIfCancellationRequested();

                // Move (rather than overwrite) if the selected path was new at confirmation.
                // A competing file created since selection is not silently replaced.
                if (replaceExisting && File.Exists(outputPath))
                    File.Replace(staged, outputPath, null);
                else
                    File.Move(staged, outputPath);
                return new RstBuilderResult(result.ExitCode, result.Output, result.Errors, outputPath, result.GeometryWarning);
            }
            finally
            {
                DeleteScratch(staging);
            }
        }

        private static void DeleteScratch(string directory)
        {
            try { Directory.Delete(directory, true); }
            catch (Exception error) when (FileErrors.IsExpected(error)) { }
        }

        private static string CheckGeometry(string lua, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            // The same disk snapshot used by RstBuilder, not the live source editor.
            // This isolated parser belongs to the background run (never share the UI worker).
            using (var parser = new LuaDiagnostics())
            {
                string warning = LuaGeometryPublicationCheck.Warning(parser.Analyze(File.ReadAllText(lua)));
                cancellation.ThrowIfCancellationRequested();
                return warning;
            }
        }

        private static RstBuilderResult Run(string builder, string json, string lua, CancellationToken cancellation,
            string outputPath = null)
        {
            string arguments = RstBuilderProcess.ValidationArguments(json, lua) +
                (outputPath == null ? "" : $" -o \"{outputPath}\"");
            var result = RstBuilderProcess.Run(builder, arguments, Path.GetDirectoryName(builder), Timeout, cancellation);
            string warning = result.ExitCode == 0 ? CheckGeometry(lua, cancellation) : null;
            return new RstBuilderResult(result.ExitCode, result.Output, result.Errors, geometryWarning: warning);
        }
    }
}
