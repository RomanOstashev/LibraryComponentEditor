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
                RedirectStandardError = true
            };

            using (var process = Process.Start(start))
            {
                if (process == null)
                    throw new IOException("Не удалось запустить RstBuilder.");
                using (var outputBytes = new MemoryStream())
                using (var errorBytes = new MemoryStream())
                try
                {
                    var output = process.StandardOutput.BaseStream.CopyToAsync(outputBytes);
                    var errors = process.StandardError.BaseStream.CopyToAsync(errorBytes);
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
                    return (process.ExitCode, DecodeOutput(outputBytes.ToArray()), DecodeOutput(errorBytes.ToArray()));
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

        private static string DecodeOutput(byte[] bytes)
        {
            if (bytes.Length == 0)
                return "";
            if (bytes.Length >= 2 && bytes[0] == 0xff && bytes[1] == 0xfe)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 2 && bytes[0] == 0xfe && bytes[1] == 0xff)
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

            // STDL 4.4 uses UTF-16LE without BOM. Newer compatible builders can emit UTF-8.
            // Decode strictly first; NUL/control bytes in raw UTF-16 are not diagnostic text.
            try
            {
                string utf8 = new UTF8Encoding(false, true).GetString(bytes);
                if (utf8.IndexOf('\0') >= 0 || LooksLikeUtf16(bytes))
                    return Encoding.Unicode.GetString(bytes);
                return utf8;
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Unicode.GetString(bytes);
            }
        }

        private static bool LooksLikeUtf16(byte[] bytes)
        {
            if (bytes.Length < 4 || bytes.Length % 2 != 0)
                return false;
            int lowHighBytes = 0;
            for (int i = 1; i < bytes.Length; i += 2)
                if (bytes[i] <= 0x08)
                    lowHighBytes++;
            // Cyrillic UTF-16LE has U+04xx code units. An isolated control/ANSI sequence
            // in UTF-8 is not enough to reinterpret the whole stream.
            return lowHighBytes >= 2 && lowHighBytes * 2 > bytes.Length / 2;
        }

        internal static string ValidationArguments(string json, string lua) =>
            $"\"{json}\" \"{lua}\" -s {RstBuilderRunner.StdlVersion}";
    }
}
