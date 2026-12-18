using System;
using System.Diagnostics;
using System.IO;

namespace LibraryComponentEditor.Setup
{
    internal static class PluginInstaller
    {
        internal const string PluginName = "LibraryComponentEditor";

        internal static void Install(string location)
        {
            if (!File.Exists(Path.Combine(location, "Renga.exe")))
                throw new DirectoryNotFoundException("В выбранной папке отсутствует Renga.exe.");
            if (Process.GetProcessesByName("Renga").Length != 0)
                throw new InvalidOperationException("Закройте все окна Renga и запустите установку повторно.");

            var plugins = Path.Combine(location, "Plugins");
            var target = Path.Combine(plugins, PluginName);
            var staging = Path.Combine(plugins, Guid.NewGuid().ToString("N"));
            var backup = Path.Combine(plugins, Guid.NewGuid().ToString("N"));
            var scratch = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            try
            {
                try { Directory.CreateDirectory(staging); }
                catch (UnauthorizedAccessException error)
                {
                    throw new InvalidOperationException(
                        "Нет доступа к папке Plugins. Если у вас есть права администратора, запустите Setup.exe от имени администратора.", error);
                }

                RengaSdkArchive.Prepare(staging, scratch);
                CopyPackageFiles(staging);

                CopyComponentFiles("SourceEditor", staging);
                CopyComponentFiles("LuaParser", Path.Combine(staging, "LuaParser"));

                if (Directory.Exists(target))
                    Directory.Move(target, backup);
                try { Directory.Move(staging, target); }
                catch
                {
                    if (Directory.Exists(backup))
                        Directory.Move(backup, target);
                    throw;
                }
                Clean(backup);
            }
            finally
            {
                Clean(staging);
                Clean(scratch);
            }
        }

        private static void CopyPackageFiles(string destination)
        {
            using (var files = typeof(PluginInstaller).Assembly.GetManifestResourceStream("PackageFiles.txt"))
            using (var reader = new StreamReader(files))
            {
                string entry;
                while ((entry = reader.ReadLine()) != null)
                {
                    var name = Path.GetFileName(entry);
                    File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name), Path.Combine(destination, name));
                }
            }
        }

        private static void CopyComponentFiles(string component, string destination)
        {
            Directory.CreateDirectory(destination);
            string source = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, component);
            foreach (var file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        private static void Clean(string directory)
        {
            if (!Directory.Exists(directory))
                return;
            try { Directory.Delete(directory, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
