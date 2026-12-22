using System;
using System.IO;
using System.Text;

namespace LibraryComponentEditor.Stdl
{
    internal sealed class RstBuilderSettings
    {
        private static readonly object SettingsLock = new object();
        private readonly string _settingsPath;

        internal RstBuilderSettings() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LibraryComponentEditor", "rstbuilder.path")) { }

        internal RstBuilderSettings(string settingsPath) => _settingsPath = settingsPath;

        internal string ReadPath()
        {
            lock (SettingsLock)
                return File.Exists(_settingsPath) ? File.ReadAllText(_settingsPath) : "";
        }

        internal static bool IsAvailable(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;
            try
            {
                return string.Equals(Path.GetFileName(path), "RstBuilder.exe", StringComparison.OrdinalIgnoreCase)
                    && Path.IsPathRooted(path) && File.Exists(path);
            }
            catch (Exception error) when (error is ArgumentException || error is NotSupportedException)
            {
                return false;
            }
        }

        internal string SavePath(string path)
        {
            path = Path.GetFullPath(path.Trim());
            if (!IsAvailable(path))
                throw new IOException("Выберите существующий файл RstBuilder.exe из комплекта STDL SDK.");

            lock (SettingsLock)
            {
                string folder = Path.GetDirectoryName(_settingsPath);
                Directory.CreateDirectory(folder);
                string temporary = Path.Combine(folder, ".lce-" + Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    File.WriteAllText(temporary, path, new UTF8Encoding(false));
                    if (File.Exists(_settingsPath))
                        File.Replace(temporary, _settingsPath, null);
                    else
                        File.Move(temporary, _settingsPath);
                }
                finally
                {
                    if (File.Exists(temporary))
                        File.Delete(temporary);
                }
            }
            return path;
        }
    }
}
