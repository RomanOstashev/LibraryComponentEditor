using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;

namespace LibraryComponentEditor.Stdl
{
    // A verified lease denies writes/replacement of the binaries during both probe and actual run.
    // The fingerprint is recalculated from those same handles, not file timestamps or a persisted claim.
    internal sealed class RstBuilderCompatibility : IDisposable
    {
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, (string Fingerprint, string Version)> Proofs =
            new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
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

                lease.Version = RstBuilderCompatibilityProbe.Verify(lease.Path, cancellation);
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

        public void Dispose()
        {
            _library?.Dispose();
            _binary.Dispose();
        }
    }
}
