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

        internal static void ReplaceScriptText(string path, string expected, string text)
        {
            lock (TextLock)
                WriteText(path, text, CheckScriptText(path, expected));
        }

        internal static void ReplaceWithScript(string path, string before, string after, TemplateScriptEdit script)
        {
            lock (TextLock)
            {
                CheckText(path, before);
                var scriptEncoding = CheckScriptText(script.Path, script.Before);
                if (!script.HasChanges)
                {
                    WriteText(path, after);
                    return;
                }

                WriteText(script.Path, script.After, scriptEncoding);
                try
                {
                    // Recheck before committing to preserve any edit made by another process.
                    ReplaceExpectedText(path, before, after);
                }
                catch (Exception failure) when (FileErrors.IsExpected(failure))
                {
                    try
                    {
                        CheckScriptText(script.Path, script.After);
                        WriteText(script.Path, script.Before, scriptEncoding);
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

        private static void CheckText(string path, string expected) =>
            CheckExpectedText(path, File.ReadAllText(path), expected);

        private static Encoding CheckScriptText(string path, string expected)
        {
            using (var input = File.OpenRead(path))
            {
                var encoding = ScriptFileEncoding.Detect(input);
                using (var reader = new StreamReader(input, encoding, detectEncodingFromByteOrderMarks: false))
                {
                    try
                    {
                        CheckExpectedText(path, reader.ReadToEnd(), expected);
                        return encoding;
                    }
                    catch (DecoderFallbackException error)
                    {
                        throw new IOException($"Файл {Path.GetFileName(path)} не удалось прочитать без потерь. "
                            + "Преобразуйте его в UTF-8 перед сохранением.", error);
                    }
                }
            }
        }

        private static void CheckExpectedText(string path, string actual, string expected)
        {
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
                throw new IOException($"Файл {Path.GetFileName(path)} изменился после загрузки. Перечитайте файл.");
        }

        private static void WriteText(string path, string text, Encoding encoding = null)
        {
            Replace(path, output =>
            {
                using (var writer = new StreamWriter(output, encoding ?? Utf8, 1024, leaveOpen: true))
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
