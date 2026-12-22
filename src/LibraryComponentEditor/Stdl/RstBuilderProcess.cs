using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LibraryComponentEditor.Stdl
{
    internal static class RstBuilderProcess
    {
        internal static (int ExitCode, string Output, string Errors) Run(string builder, string arguments,
            string directory, TimeSpan timeout, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            var start = new ProcessStartInfo(builder)
            {
                Arguments = arguments,
                WorkingDirectory = directory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                // Official RstBuilder 4.4 writes UTF-16LE to redirected console streams.
                StandardOutputEncoding = Encoding.Unicode,
                StandardErrorEncoding = Encoding.Unicode
            };

            using (var process = Process.Start(start))
            {
                if (process == null)
                    throw new IOException("Не удалось запустить RstBuilder.");
                try
                {
                    var output = process.StandardOutput.ReadToEndAsync();
                    var errors = process.StandardError.ReadToEndAsync();
                    var elapsed = Stopwatch.StartNew();
                    while (!process.WaitForExit(100))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (elapsed.Elapsed >= timeout)
                            throw new TimeoutException($"RstBuilder не завершился за {timeout.TotalSeconds:0} секунд.");
                    }
                    cancellation.ThrowIfCancellationRequested();
                    if (!Task.WaitAll(new Task[] { output, errors }, TimeSpan.FromSeconds(2)))
                        throw new IOException("Не удалось получить вывод RstBuilder.");
                    return (process.ExitCode, output.Result, errors.Result);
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

        internal static string ValidationArguments(string json, string lua) =>
            $"\"{json}\" \"{lua}\" -s {RstBuilderRunner.StdlVersion}";
    }
}
