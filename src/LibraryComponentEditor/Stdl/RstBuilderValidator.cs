using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.Stdl
{
    internal sealed class RstBuilderResult
    {
        internal RstBuilderResult(int exitCode, string output, string errors)
        {
            ExitCode = exitCode;
            Output = output;
            Errors = errors;
        }

        internal int ExitCode { get; }
        internal string Output { get; }
        internal string Errors { get; }
    }

    internal static class RstBuilderValidator
    {
        internal const string StdlVersion = "4.4";
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

        internal static RstBuilderResult Validate(string builder, string parametersPath, string scriptPath,
            CancellationToken cancellation)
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

                return Run(builder, json, lua, cancellation);
            }
            finally
            {
                try { Directory.Delete(scratch, true); }
                catch (Exception error) when (FileErrors.IsExpected(error)) { }
            }
        }

        private static RstBuilderResult Run(string builder, string json, string lua, CancellationToken cancellation)
        {
            var start = new ProcessStartInfo(builder)
            {
                Arguments = $"\"{json}\" \"{lua}\" -s {StdlVersion}",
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
                    return new RstBuilderResult(process.ExitCode, output.Result, errors.Result);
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
