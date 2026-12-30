using System;
using System.Diagnostics;
using System.IO;

namespace LibraryComponentEditor.Setup
{
    internal static class PluginInstaller
    {
        internal const string PluginName = "LibraryComponentEditor";

        internal static string Install(InstallRequest request)
        {
            var location = request.Online ? Path.GetFullPath(request.Location) : request.Location;
            var plugins = Path.Combine(location, "Plugins");
            var target = Path.Combine(plugins, PluginName);
            if (!request.Online)
                OfflinePaths.Validate(request.SdkArchive, location, target);
            if (!File.Exists(Path.Combine(location, "Renga.exe")))
                throw new DirectoryNotFoundException("В выбранной папке отсутствует Renga.exe. Укажите папку установки Renga.");
            EnsureRengaClosed();
            var staging = Path.Combine(plugins, Guid.NewGuid().ToString("N"));
            var backup = Path.Combine(plugins, Guid.NewGuid().ToString("N"));
            var packageDirectory = PackageDirectory(request.Online);
            var temp = request.Online ? Path.GetTempPath() : OfflinePaths.TempDirectory();
            var scratch = Path.Combine(temp, Guid.NewGuid().ToString("N"));
            var prepared = Path.Combine(scratch, "Prepared");
            Directory.CreateDirectory(prepared);
            try
            {
                // Validate and prepare everything before touching the installation directory.
                RengaSdkArchive.Prepare(request, prepared, scratch);
                CopyPackageFiles(packageDirectory, prepared, !request.Online);
                CopyFiles(Path.Combine(packageDirectory, "SourceEditor"), prepared, !request.Online);
                CopyFiles(Path.Combine(packageDirectory, "LuaParser"), Path.Combine(prepared, "LuaParser"), !request.Online);

                if (!request.Online)
                    OfflinePaths.Validate(request.SdkArchive, location, target);
                try { Directory.CreateDirectory(plugins); }
                catch (UnauthorizedAccessException error)
                {
                    throw new InvalidOperationException(
                        "Нет доступа к папке Plugins. Если у вас есть права администратора, запустите Setup.exe от имени администратора.", error);
                }

                string lockPath = Path.Combine(plugins, PluginName + ".install.lock");
                if (!request.Online)
                    OfflinePaths.RequireLocalPath(lockPath, allowMissing: true);
                using (AcquireInstallLock(lockPath))
                {
                    CopyPrepared(prepared, staging);
                    EnsureRengaClosed();
                    if (!request.Online)
                        OfflinePaths.Validate(request.SdkArchive, location, target);
                    return Publish(staging, target, backup);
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

        private static FileStream AcquireInstallLock(string lockPath)
        {
            try
            {
                return new FileStream(lockPath,
                    FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (UnauthorizedAccessException error)
            {
                throw new InvalidOperationException("Нет доступа к папке Plugins. Проверьте права записи.", error);
            }
            catch (IOException error)
            {
                throw new InvalidOperationException("Не удалось создать файл блокировки установки. Если другая копия Setup.exe открыта, закройте её. " +
                    "Если она не запущена, проверьте существующий файл: " + lockPath, error);
            }
        }

        private static string Publish(string staging, string target, string backup)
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
                            "Установка не завершена. Не удалось восстановить прежнюю версию автоматически. " +
                            "Резервная копия сохранена: " + backup,
                            new AggregateException(installError, rollbackError));
                    }
                }
                throw;
            }
            return hadPrevious ? ObsoleteBackup.Remove(backup) : null;
        }

        private static void CopyPrepared(string source, string destination)
        {
            CopyFiles(source, destination);
            foreach (var directory in Directory.GetDirectories(source))
                CopyPrepared(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }

        private static string PackageDirectory(bool online)
        {
            var executable = typeof(PluginInstaller).Assembly.Location;
            if (!online)
            {
                executable = OfflinePaths.Normalize(executable);
                OfflinePaths.RequireLocalPath(executable);
            }
            return Path.GetDirectoryName(executable);
        }

        private static void CopyPackageFiles(string packageDirectory, string destination, bool requireLocal)
        {
            using (var files = typeof(PluginInstaller).Assembly.GetManifestResourceStream("PackageFiles.txt"))
            using (var reader = new StreamReader(files))
            {
                string entry;
                while ((entry = reader.ReadLine()) != null)
                {
                    CopyFile(Path.Combine(packageDirectory, Path.GetFileName(entry)), destination, requireLocal);
                }
            }
        }

        private static void CopyFiles(string source, string destination, bool requireLocal = false)
        {
            if (requireLocal)
                OfflinePaths.RequireLocalPath(source);
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source))
                CopyFile(file, destination, requireLocal);
        }

        private static void CopyFile(string source, string destination, bool requireLocal)
        {
            if (requireLocal)
                OfflinePaths.RequireLocalPath(source);
            var copy = Path.Combine(destination, Path.GetFileName(source));
            File.Copy(source, copy);
            // The new copy belongs to Setup; never alter attributes on the source package.
            var attributes = File.GetAttributes(copy);
            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                attributes &= ~FileAttributes.ReadOnly;
                File.SetAttributes(copy, attributes == 0 ? FileAttributes.Normal : attributes);
            }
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
