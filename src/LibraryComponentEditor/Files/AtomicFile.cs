using System;
using System.IO;
using System.Text;

namespace LibraryComponentEditor.Files
{
    internal static class AtomicFile
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        internal static void ReplaceText(string path, string expected, string text)
        {
            if (!string.Equals(File.ReadAllText(path), expected, StringComparison.Ordinal))
                throw new IOException("Файл изменился после загрузки. Скопируйте свои правки и перечитайте файл.");

            Replace(path, output =>
            {
                using (var writer = new StreamWriter(output, Utf8, 1024, leaveOpen: true))
                    writer.Write(text);
            });
        }

        internal static void Replace(string path, Action<Stream> write)
        {
            // Use the same volume so a failed write leaves the original intact.
            string temporary = Path.Combine(Path.GetDirectoryName(path), $".lce-{Guid.NewGuid():N}.tmp");
            var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output)
                    write(output);
                File.Replace(temporary, path, null);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }
    }
}
