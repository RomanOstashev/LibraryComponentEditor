using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.Stdl
{
    internal sealed class RstBuilderResult
    {
        internal RstBuilderResult(int exitCode, string output, string errors, string exportedPath = null, string geometryWarning = null)
        {
            ExitCode = exitCode;
            Output = output;
            Errors = errors;
            ExportedPath = exportedPath;
            GeometryWarning = geometryWarning;
        }

        internal int ExitCode { get; }
        internal string Output { get; }
        internal string Errors { get; }
        internal string ExportedPath { get; }
        internal string GeometryWarning { get; }
    }

    internal static class RstBuilderRunner
    {
        internal const string StdlVersion = "4.4";
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

        internal static RstBuilderResult Execute(string builder, string parametersPath, string scriptPath,
            CancellationToken cancellation, string outputPath = null, bool replaceExisting = false)
        {
            if (!RstBuilderSettings.IsAvailable(builder))
                throw new IOException("RstBuilder.exe недоступен. Укажите путь в настройках.");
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
            var start = new ProcessStartInfo(builder)
            {
                Arguments = $"\"{json}\" \"{lua}\" -s {StdlVersion}" +
                    (outputPath == null ? "" : $" -o \"{outputPath}\""),
                WorkingDirectory = Path.GetDirectoryName(builder),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                // RstBuilder 4.4 writes UTF-16LE to redirected console streams.
                StandardOutputEncoding = Encoding.Unicode,
                StandardErrorEncoding = Encoding.Unicode
            };

            using (var process = Process.Start(start))
            {
                if (process == null)
                    throw new IOException("Не удалось запустить RstBuilder.");
                try
                {
                    // Drain both streams concurrently so errors cannot fill a pipe and deadlock the builder.
                    var output = process.StandardOutput.ReadToEndAsync();
                    var errors = process.StandardError.ReadToEndAsync();
                    var elapsed = Stopwatch.StartNew();
                    while (!process.WaitForExit(100))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (elapsed.Elapsed >= Timeout)
                            throw new TimeoutException("RstBuilder не завершился за 60 секунд.");
                    }
                    cancellation.ThrowIfCancellationRequested();
                    if (!Task.WaitAll(new Task[] { output, errors }, TimeSpan.FromSeconds(2)))
                        throw new IOException("Не удалось получить вывод RstBuilder.");
                    string warning = process.ExitCode == 0 ? CheckGeometry(lua, cancellation) : null;
                    return new RstBuilderResult(process.ExitCode, output.Result, errors.Result, geometryWarning: warning);
                }
                finally
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                            process.WaitForExit(2000);
                        }
                    }
                    catch (Exception error) when (error is InvalidOperationException || error is Win32Exception) { }
                }
            }
        }
    }
}
