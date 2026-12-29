using System;
using System.Diagnostics;
using System.IO;

namespace LibraryComponentEditor.Setup
{
    internal static class PluginInstaller
    {
        internal const string PluginName = "LibraryComponentEditor";

        internal static void Install(InstallRequest request)
        {
            var location = Path.GetFullPath(request.Location);
            if (!File.Exists(Path.Combine(location, "Renga.exe")))
                throw new DirectoryNotFoundException("В выбранной папке отсутствует Renga.exe.");
            EnsureRengaClosed();

            var plugins = Path.Combine(location, "Plugins");
            var target = Path.Combine(plugins, PluginName);
            if (!request.Online && request.SdkArchive.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Скопируйте ZIP-архив за пределы папки обновляемого плагина.");
            var staging = Path.Combine(plugins, Guid.NewGuid().ToString("N"));
            var backup = Path.Combine(plugins, Guid.NewGuid().ToString("N"));
            var scratch = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var prepared = Path.Combine(scratch, "Prepared");
            Directory.CreateDirectory(prepared);
            try
            {
                // Validate and prepare everything before touching the installation directory.
                RengaSdkArchive.Prepare(request, prepared, scratch);
                CopyPackageFiles(prepared);
                CopyComponentFiles("SourceEditor", prepared);
                CopyComponentFiles("LuaParser", Path.Combine(prepared, "LuaParser"));

                try { Directory.CreateDirectory(plugins); }
                catch (UnauthorizedAccessException error)
                {
                    throw new InvalidOperationException(
                        "Нет доступа к папке Plugins. Если у вас есть права администратора, запустите Setup.exe от имени администратора.", error);
                }

                using (AcquireInstallLock(plugins))
                {
                    CopyPrepared(prepared, staging);
                    EnsureRengaClosed();
                    Publish(staging, target, backup);
                }
            }
            finally
            {
                Clean(staging);
                Clean(scratch);
            }
        }

        private static void EnsureRengaClosed()
        {
            var processes = Process.GetProcessesByName("Renga");
            try
            {
                if (processes.Length != 0)
                    throw new InvalidOperationException("Закройте все окна Renga и запустите установку повторно.");
            }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }
        }

        private static FileStream AcquireInstallLock(string plugins)
        {
            try
            {
                return new FileStream(Path.Combine(plugins, PluginName + ".install.lock"),
                    FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (UnauthorizedAccessException error)
            {
                throw new InvalidOperationException("Нет доступа к папке Plugins. Проверьте права записи.", error);
            }
            catch (IOException error)
            {
                throw new InvalidOperationException("Не удалось заблокировать установку. Закройте другую копию Setup.exe и повторите.", error);
            }
        }

        private static void Publish(string staging, string target, string backup)
        {
            bool hadPrevious = Directory.Exists(target);
            if (hadPrevious)
                Directory.Move(target, backup);
            try
            {
                Directory.Move(staging, target);
            }
            catch (Exception installError)
            {
                if (hadPrevious)
                {
                    try { Directory.Move(backup, target); }
                    catch (Exception rollbackError)
                    {
                        throw new InvalidOperationException(
                            "Установка не завершена и автоматически восстановить прежнюю версию не удалось. " +
                            "Резервная копия сохранена: " + backup,
                            new AggregateException(installError, rollbackError));
                    }
                }
                throw;
            }
            if (hadPrevious)
                Clean(backup);
        }

        private static void CopyPrepared(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
            foreach (var directory in Directory.GetDirectories(source))
                CopyPrepared(directory, Path.Combine(destination, Path.GetFileName(directory)));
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
