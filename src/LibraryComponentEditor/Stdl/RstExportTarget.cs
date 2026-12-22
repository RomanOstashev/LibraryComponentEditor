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

            // Reject changes since the dialog. FileShare.Delete is needed for File.Replace,
            // but deny in-place writes while retaining the read handle through commit.
            using (var file = File.Open(Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                if (!_confirmedHash.SequenceEqual(Hash(file)))
                    throw new IOException("Файл RST изменился после подтверждения замены. Повторите экспорт.");
                File.Replace(staged, Path, null);
            }
        }

        private static byte[] Hash(Stream file)
        {
            using (var sha = SHA256.Create())
                return sha.ComputeHash(file);
        }
    }
}
