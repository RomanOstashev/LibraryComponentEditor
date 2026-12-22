using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace LibraryComponentEditor.Stdl
{
    // The user's confirmation covers the file observed before the confirmation prompt.
    internal sealed class RstExportTarget
    {
        private readonly byte[] _confirmedHash;
        internal string Path { get; }
        internal bool Exists => _confirmedHash != null;

        internal RstExportTarget(string path)
        {
            Path = System.IO.Path.GetFullPath(path);
            if (!string.Equals(System.IO.Path.GetExtension(Path), ".rst", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Укажите файл с расширением .rst.");
            if (File.Exists(Path))
                using (var file = File.Open(Path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    _confirmedHash = Hash(file);
        }

        internal void Publish(string staged)
        {
            if (!Exists)
            {
                // Refuse to overwrite any file which appeared after selection.
                File.Move(staged, Path);
                return;
            }

            // Secure the actual file at the chosen path by moving it to a unique recovery
            // name first. A path-based File.Replace after checking an opened handle is not
            // a compare-and-swap: another process can rename that path even with sharing locks.
            // Every move below refuses to overwrite a competing file.
            string recovery = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path),
                ".lce-recovery-" + Guid.NewGuid().ToString("N") + ".rst");
            File.Move(Path, recovery);
            try
            {
                using (var file = File.Open(recovery, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (!_confirmedHash.SequenceEqual(Hash(file)))
                        throw new IOException("Файл RST изменился после подтверждения замены. Повторите экспорт.");
                    File.Move(staged, Path);
                }
            }
            catch (Exception error)
            {
                try { File.Move(recovery, Path); }
                catch (Exception restore) when (restore is IOException || restore is UnauthorizedAccessException)
                {
                    // Another writer may already have created a new file at the destination.
                    // Preserve both files, tell the user where the original is, and never overwrite it.
                    throw new IOException("Экспорт не завершён: " + error.Message +
                        $" Предыдущий файл сохранён по пути {recovery}. " + restore.Message, new AggregateException(error, restore));
                }
                throw;
            }

            // Publication succeeded. A cleanup failure must not report a successfully created RST
            // as failed; the prior file remains recoverable rather than being discarded.
            try { File.Delete(recovery); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
        }

        private static byte[] Hash(Stream file)
        {
            using (var sha = SHA256.Create())
                return sha.ComputeHash(file);
        }
    }
}
