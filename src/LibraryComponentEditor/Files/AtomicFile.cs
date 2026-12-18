using System;
using System.IO;
using System.Text;

namespace LibraryComponentEditor.Files
{
    internal static class AtomicFile
    {
        private static readonly object TextLock = new object();
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        internal static void ReplaceText(string path, string expected, string text)
        {
            lock (TextLock)
                ReplaceExpectedText(path, expected, text);
        }

        internal static void ReplaceWithScript(string path, string before, string after, TemplateScriptEdit script)
        {
            lock (TextLock)
            {
                CheckText(path, before);
                CheckText(script.Path, script.Before);
                if (!script.HasChanges)
                {
                    WriteText(path, after);
                    return;
                }

                WriteText(script.Path, script.After);
                try
                {
                    // Recheck before committing to preserve any edit made by another process.
                    ReplaceExpectedText(path, before, after);
                }
                catch (Exception failure) when (FileErrors.IsExpected(failure))
                {
                    try
                    {
                        ReplaceExpectedText(script.Path, script.After, script.Before);
                    }
                    catch (Exception rollback) when (FileErrors.IsExpected(rollback))
                    {
                        throw new IOException("Не удалось сохранить parameters.json и восстановить script.lua. "
                            + failure.Message + " " + rollback.Message, new AggregateException(failure, rollback));
                    }
                    throw;
                }
            }
        }

        // The caller holds TextLock, including when a linked save needs to roll back.
        private static void ReplaceExpectedText(string path, string expected, string text)
        {
            CheckText(path, expected);
            WriteText(path, text);
        }

        private static void CheckText(string path, string expected)
        {
            if (!string.Equals(File.ReadAllText(path), expected, StringComparison.Ordinal))
                throw new IOException($"Файл {Path.GetFileName(path)} изменился после загрузки. Перечитайте файл.");
        }

        private static void WriteText(string path, string text)
        {
            Replace(path, output =>
            {
                using (var writer = new StreamWriter(output, Utf8, 1024, leaveOpen: true))
                    writer.Write(text);
            });
        }

        private static void Replace(string path, Action<Stream> write)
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
