using System;
using System.IO;
using System.Linq;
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
                WriteScriptText(path, expected, text);
        }

        internal static void ReplaceScriptWithParametersSnapshot(string path, string expected, string text,
            string parametersPath, string expectedParameters)
        {
            lock (TextLock)
            using (var input = File.OpenRead(parametersPath))
            {
                CheckJsonText(input, parametersPath, expectedParameters);
                // Prevent a write/rename to the verified JSON while the Lua
                // edit is staged and published.
                WriteScriptText(path, expected, text);
            }
        }

        internal static void ReplaceWithScript(string path, string before, string after, TemplateScriptEdit script)
        {
            lock (TextLock)
            {
                CheckText(path, before);
                if (script.HasChanges)
                    WriteScriptText(script.Path, script.Before, script.After);
                try
                {
                    // Hold the verified Lua version through JSON publication,
                    // whether the linked operation changed Lua or only read it.
                    CommitLinkedParameters(path, before, after, script);
                }
                catch (Exception failure) when (script.HasChanges && FileErrors.IsExpected(failure))
                {
                    try
                    {
                        WriteScriptText(script.Path, script.After, script.Before);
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

        internal static void CommitLinkedParameters(string path, string before, string after, TemplateScriptEdit script)
        {
            lock (TextLock)
            using (var input = File.OpenRead(script.Path))
            {
                CheckScriptText(input, script.Path, script.After);
                ReplaceExpectedText(path, before, after);
            }
        }

        internal static void CopySavedPair(string parameters, string script, string jsonCopy, string scriptCopy)
        {
            // The same lock protects LCE's linked writes; open both handles before copying either file.
            // FileShare.Read denies both in-place writes and atomic replacements during the snapshot.
            lock (TextLock)
            using (var json = new FileStream(parameters, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var lua = new FileStream(script, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var jsonOutput = new FileStream(jsonCopy, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var scriptOutput = new FileStream(scriptCopy, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                json.CopyTo(jsonOutput);
                lua.CopyTo(scriptOutput);
            }
        }

        // The caller holds TextLock, including when a linked save needs to roll back.
        private static void ReplaceExpectedText(string path, string expected, string text)
        {
            CheckText(path, expected);
            WriteText(path, text, Utf8, staged => CommitExpectedText(path, expected, staged));
        }

        // Recheck at the actual publication boundary, not before staging a potentially
        // large document. FileShare.Delete is required by File.Replace; as with Lua,
        // it cannot prevent another process atomically renaming this path.
        internal static void CommitExpectedText(string path, string expected, string staged)
        {
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                CheckJsonText(input, path, expected);
                File.Replace(staged, path, null);
            }
        }

        private static void CheckJsonText(Stream input, string path, string expected)
        {
            using (var reader = new StreamReader(input, Encoding.UTF8, true, 1024, leaveOpen: true))
                CheckExpectedText(path, reader.ReadToEnd(), expected);
        }

        private static void CheckText(string path, string expected) =>
            CheckExpectedText(path, File.ReadAllText(path), expected);

        private static Encoding CheckScriptText(string path, string expected)
        {
            using (var input = File.OpenRead(path))
                return CheckScriptText(input, path, expected);
        }

        private static Encoding CheckScriptText(FileStream input, string path, string expected)
        {
            var encoding = ScriptFileEncoding.Detect(input);
            using (var reader = new StreamReader(input, encoding, false, 1024, leaveOpen: true))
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

        private static void WriteScriptText(string path, string expected, string text)
        {
            var encoding = CheckScriptText(path, expected);
            WriteText(path, text, encoding, staged =>
            {
                // Check after staging the new version and deny in-place writes through replacement.
                // Delete sharing is required by File.Replace; another atomic rename cannot be locked out.
                using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    var current = CheckScriptText(input, path, expected);
                    if (current.CodePage != encoding.CodePage || !current.GetPreamble().SequenceEqual(encoding.GetPreamble()))
                        throw new IOException($"Кодировка файла {Path.GetFileName(path)} изменилась. Перечитайте файл.");
                    File.Replace(staged, path, null);
                }
            });
        }

        private static void CheckExpectedText(string path, string actual, string expected)
        {
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
                throw new IOException($"Файл {Path.GetFileName(path)} изменился после загрузки. Перечитайте файл.");
        }

        private static void WriteText(string path, string text, Encoding encoding, Action<string> commit)
        {
            Replace(path, output =>
            {
                using (var writer = new StreamWriter(output, encoding, 1024, leaveOpen: true))
                    writer.Write(text);
            }, commit);
        }

        private static void Replace(string path, Action<Stream> write, Action<string> commit)
        {
            // Use the same volume so a failed write leaves the original intact.
            string temporary = Path.Combine(Path.GetDirectoryName(path), $".lce-{Guid.NewGuid():N}.tmp");
            var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output)
                    write(output);
                commit(temporary);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }
    }
}
