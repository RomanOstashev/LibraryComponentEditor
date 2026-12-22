using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace LibraryComponentEditor.Stdl
{
    internal static class RstBuilderCompatibilityProbe
    {
        private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

        internal static string Verify(string builder, CancellationToken cancellation)
        {
            using (var temporary = new StdlScratchDirectory("LCE-builder-probe-"))
            {
                string scratch = temporary.Path;
                var version = RstBuilderProcess.Run(builder, "--version", scratch, ProbeTimeout, cancellation);
                string versionText = DecodeVersionText(version.Output + "\n" + version.Errors);
                var match = Regex.Match(versionText, @"\bRstBuilder\s+version\s*[:=]?\s*(\d+(?:\.\d+){1,3})\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (version.ExitCode != 0 || !match.Success)
                    throw new IOException("Не удалось определить версию RstBuilder: " + Details(versionText));
                string versionNumber = match.Groups[1].Value;

                string json = System.IO.Path.Combine(scratch, "parameters.json");
                string lua = System.IO.Path.Combine(scratch, "script.lua");
                var utf8 = new UTF8Encoding(false);
                File.WriteAllText(json,
                    "{\"metadata\":{\"defaultName\":\"LCE probe\",\"description\":\"Compatibility probe\",\"version\":\"1.0.0\",\"author\":\"LCE\"},\"styleParameters\":[],\"ports\":[]}", utf8);
                File.WriteAllText(lua,
                    "local body = CreateBlock(1, 1, 1)\nlocal geometry = ModelGeometry()\ngeometry:AddSolid(body)\nStyle.SetDetailedGeometry(geometry)\n", utf8);
                var result = RstBuilderProcess.Run(builder, RstBuilderProcess.ValidationArguments(json, lua), scratch, ProbeTimeout, cancellation);
                if (result.ExitCode != 0 || Directory.EnumerateFiles(scratch, "*.rst", SearchOption.AllDirectories).Any())
                    throw new IOException($"RstBuilder {versionNumber}: поддержка STDL {RstBuilderRunner.StdlVersion} не подтверждена. " +
                        Details(result.Errors + "\n" + result.Output));
                return versionNumber;
            }
        }

        // Newer versions may use UTF-8 rather than UTF-16LE for console output.
        // Recover ASCII version text from paired bytes without guessing any code page for user data.
        private static string DecodeVersionText(string text)
        {
            if (text.IndexOf("RstBuilder", StringComparison.OrdinalIgnoreCase) >= 0)
                return text;
            byte[] bytes = Encoding.Unicode.GetBytes(text);
            return Encoding.UTF8.GetString(bytes);
        }

        private static string Details(string text)
        {
            text = text.Trim();
            return text.Length == 0 ? "Сборщик не вернул сообщение." :
                text.Length <= 1000 ? text : text.Substring(0, 1000) + "…";
        }
    }
}
