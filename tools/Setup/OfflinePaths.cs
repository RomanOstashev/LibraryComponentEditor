using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace LibraryComponentEditor.Setup
{
    internal static class OfflinePaths
    {
        internal static string Normalize(string path)
        {
            // Path.GetFullPath on .NET Framework may expand short names before our reparse check.
            // Normalize lexically, without touching the file system, then inspect one component at a time.
            string absolute = path.Replace('/', '\\');
            if (absolute.StartsWith(@"\\", StringComparison.Ordinal))
                throw LocalPathRequired(path);
            if (absolute.Length < 2 || absolute[1] != ':')
            {
                string current = Environment.CurrentDirectory;
                if (!IsDrivePath(current))
                    throw LocalPathRequired(path);
                absolute = absolute.StartsWith("\\", StringComparison.Ordinal)
                    ? current.Substring(0, 2) + absolute
                    : current.TrimEnd('\\') + "\\" + absolute;
            }
            if (!IsDrivePath(absolute))
                throw LocalPathRequired(path);

            var parts = new List<string>();
            foreach (var part in absolute.Substring(3).Split('\\'))
            {
                if (part.Length == 0 || part == ".")
                    continue;
                if (part == "..")
                {
                    if (parts.Count != 0)
                        parts.RemoveAt(parts.Count - 1);
                    continue;
                }
                if (part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal))
                    throw new ArgumentException("Некорректный локальный путь: " + path);
                parts.Add(part);
            }
            return absolute.Substring(0, 3) + string.Join("\\", parts);
        }

        private static bool IsDrivePath(string path) =>
            path.Length >= 3 && ((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z')) &&
            path[1] == ':' && path[2] == '\\';

        internal static void Validate(string archive, string location, string target)
        {
            // Validate from the drive root downward. Never test the leaf through an unchecked junction.
            var archiveIdentity = Inspect(archive, false, "Локальный архив Renga SDK не найден: ");
            var targetIdentity = Inspect(target, true);
            if (archiveIdentity.StartsWith(targetIdentity + "\\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Скопируйте ZIP-архив за пределы папки обновляемого плагина.");
            Inspect(Path.Combine(location, "Renga.exe"), true);
        }

        internal static void RequireLocalPath(string path, bool allowMissing = false) =>
            Inspect(path, allowMissing);

        internal static string TempDirectory()
        {
            // Win32 supplies the temporary path without opening it. Validate it before creating
            // any scratch files; .NET Framework's GetTempPath can normalize/expand the path.
            var path = new StringBuilder(32768);
            uint length = GetTempPath(path.Capacity, path);
            if (length == 0 || length >= path.Capacity)
                throw new IOException("Не удалось определить путь временной папки.");
            try
            {
                string directory = Normalize(path.ToString());
                RequireLocalPath(directory);
                return directory;
            }
            catch (Exception error) when (error is IOException || error is InvalidOperationException || error is ArgumentException)
            {
                throw new InvalidOperationException("Для офлайн-установки TEMP должен указывать на доступную локальную папку без ссылок. " + error.Message, error);
            }
        }

        private static string Inspect(string path, bool allowMissing, string missingMessage = "Локальный файл или папка не найдены: ")
        {
            if (!IsDrivePath(path))
                throw LocalPathRequired(path);
            var root = path.Substring(0, 3);

            // SUBST/device aliases can hide both a network path and another name for the target.
            var device = new StringBuilder(32768);
            if (QueryDosDevice(root.Substring(0, 2), device, device.Capacity) == 0)
                throw LocalPathRequired(path);
            var volume = device.ToString().Split('\0')[0];
            if (!volume.StartsWith(@"\Device\", StringComparison.OrdinalIgnoreCase))
                throw LocalPathRequired(path);
            var driveType = new DriveInfo(root).DriveType;
            if (driveType != DriveType.Fixed && driveType != DriveType.Removable &&
                driveType != DriveType.CDRom && driveType != DriveType.Ram)
                throw LocalPathRequired(path);

            var parts = path.Substring(root.Length).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var existing = root;
            var missing = new StringBuilder();
            foreach (var part in parts)
            {
                if (missing.Length != 0)
                {
                    missing.Append('\\').Append(part);
                    continue;
                }

                var next = Path.Combine(existing, part);
                uint attributes = GetFileAttributes(next);
                if (attributes == uint.MaxValue)
                {
                    int error = Marshal.GetLastWin32Error();
                    // Only a missing component can be skipped for an as-yet uncreated destination.
                    if (error != 2 && error != 3)
                        throw new IOException("Не удалось безопасно проверить локальный путь: " + next);
                    if (!allowMissing)
                        throw new FileNotFoundException(missingMessage + path);
                    missing.Append('\\').Append(part);
                }
                else
                {
                    if (((FileAttributes)attributes & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidOperationException(
                            "Для офлайн-установки укажите физический локальный путь без ссылок и точек повторной обработки: " + next);
                    existing = next;
                }
            }

            // Compare physical device + long path so 8.3 names and duplicate drive letters cannot
            // disguise an archive stored inside the plugin being replaced.
            var longPath = new StringBuilder(32768);
            uint length = GetLongPathName(existing, longPath, longPath.Capacity);
            if (length == 0 || length >= longPath.Capacity)
                throw new IOException("Не удалось определить физический локальный путь: " + existing);
            return volume + longPath.ToString().Substring(root.Length - 1).TrimEnd('\\') + missing;
        }

        private static InvalidOperationException LocalPathRequired(string path) =>
            new InvalidOperationException("Для офлайн-установки укажите путь на локальном диске, без сетевых папок и подменённых дисков: " + path);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint QueryDosDevice(string deviceName, StringBuilder targetPath, int capacity);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetTempPath(int capacity, StringBuilder path);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFileAttributes(string path);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetLongPathName(string shortPath, StringBuilder longPath, int capacity);
    }
}
