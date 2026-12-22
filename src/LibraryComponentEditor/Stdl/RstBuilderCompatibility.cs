using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.Stdl
{
    // A verified lease denies writes/replacement of the binaries during both probe and actual run.
    // The fingerprint is recalculated from those same handles, not file timestamps or a persisted claim.
    internal sealed class RstBuilderCompatibility : IDisposable
    {
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, (string Fingerprint, string Version)> Proofs =
            new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);
        private readonly FileStream _binary;
        private readonly FileStream _library;
        internal string Path { get; }
        internal string Version { get; private set; }

        private RstBuilderCompatibility(string path)
        {
            if (!RstBuilderSettings.IsAvailable(path))
                throw new IOException("Выберите существующий файл RstBuilder.exe из комплекта STDL SDK.");
            Path = System.IO.Path.GetFullPath(path);
            _binary = File.Open(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                string library = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path), "StyleTemplate.dll");
                // Official SDKs distribute the DLL alongside the executable.
                // Include it in the proof if present; never accept an absent required dependency
                // on the basis of the executable's version alone.
                if (File.Exists(library))
                    _library = File.Open(library, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
            catch
            {
                _binary.Dispose();
                throw;
            }
        }

        internal static RstBuilderCompatibility OpenVerified(string path, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            var lease = new RstBuilderCompatibility(path);
            try
            {
                string fingerprint = lease.Fingerprint();
                cancellation.ThrowIfCancellationRequested();
                lock (CacheLock)
                {
                    if (Proofs.TryGetValue(lease.Path, out var proof) && proof.Fingerprint == fingerprint)
                    {
                        lease.Version = proof.Version;
                        return lease;
                    }
                    Proofs.Remove(lease.Path);
                }

                lease.Verify(cancellation);
                cancellation.ThrowIfCancellationRequested();
                lock (CacheLock)
                {
                    // Only retain successful results, and cap long-running sessions' cache.
                    if (Proofs.Count >= 16)
                        Proofs.Clear();
                    Proofs[lease.Path] = (fingerprint, lease.Version);
                }
                return lease;
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        internal static string CachedVersion(string path)
        {
            if (!RstBuilderSettings.IsAvailable(path))
                return null;
            using (var lease = new RstBuilderCompatibility(path))
            {
                string fingerprint = lease.Fingerprint();
                lock (CacheLock)
                    return Proofs.TryGetValue(lease.Path, out var proof) && proof.Fingerprint == fingerprint
                        ? proof.Version : null;
            }
        }

        private string Fingerprint()
        {
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(_binary)) + ":" +
                    (_library == null ? "" : Convert.ToBase64String(sha.ComputeHash(_library)));
        }

        private void Verify(CancellationToken cancellation)
        {
            string scratch = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "LCE-builder-probe-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            try
            {
                var version = RstBuilderProcess.Run(Path, "--version", scratch, ProbeTimeout, cancellation);
                string versionText = DecodeVersionText(version.Output + "\n" + version.Errors);
                var match = Regex.Match(versionText, @"\bRstBuilder\s+version\s*[:=]?\s*(\d+(?:\.\d+){1,3})\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (version.ExitCode != 0 || !match.Success)
                    throw new IOException("Не удалось определить версию RstBuilder: " + Details(versionText));
                Version = match.Groups[1].Value;

                string json = System.IO.Path.Combine(scratch, "parameters.json");
                string lua = System.IO.Path.Combine(scratch, "script.lua");
                var utf8 = new UTF8Encoding(false);
                File.WriteAllText(json,
                    "{\"metadata\":{\"defaultName\":\"LCE probe\",\"description\":\"Compatibility probe\",\"version\":\"1.0.0\",\"author\":\"LCE\"},\"styleParameters\":[],\"ports\":[]}", utf8);
                File.WriteAllText(lua,
                    "local body = CreateBlock(1, 1, 1)\nlocal geometry = ModelGeometry()\ngeometry:AddSolid(body)\nStyle.SetDetailedGeometry(geometry)\n", utf8);
                var result = RstBuilderProcess.Run(Path, RstBuilderProcess.ValidationArguments(json, lua), scratch, ProbeTimeout, cancellation);
                if (result.ExitCode != 0 || Directory.EnumerateFiles(scratch, "*.rst", SearchOption.AllDirectories).Any())
                    throw new IOException($"RstBuilder {Version}: поддержка STDL {RstBuilderRunner.StdlVersion} не подтверждена. " +
                        Details(result.Errors + "\n" + result.Output));
            }
            finally
            {
                try { Directory.Delete(scratch, true); }
                catch (Exception error) when (FileErrors.IsExpected(error)) { }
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

        public void Dispose()
        {
            _library?.Dispose();
            _binary.Dispose();
        }
    }
}
