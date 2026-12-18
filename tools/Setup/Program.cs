using System;
using System.Windows.Forms;
using LibraryComponentEditor.Setup;
using Microsoft.Win32;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool interactive = args.Length == 0;
        try
        {
            string location;
            if (interactive)
            {
                using (var dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "Выберите папку установки Renga, в которой находится Renga.exe.";
                    dialog.ShowNewFolderButton = false;
                    using (var key = Registry.LocalMachine.OpenSubKey(
                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{AD5DA106-F1CF-453A-9E44-510164E2F932}"))
                        dialog.SelectedPath = key?.GetValue("InstallLocation") as string ?? "";
                    if (dialog.ShowDialog() != DialogResult.OK)
                        return 0;
                    location = dialog.SelectedPath;
                }
            }
            else if (args.Length == 2 && args[0] == "--install")
                location = args[1];
            else
                throw new ArgumentException("Usage: Setup.exe --install \"Renga installation directory\"");

            PluginInstaller.Install(location);
            if (interactive)
                MessageBox.Show("Плагин установлен. Запустите Renga и откройте проект.", PluginInstaller.PluginName);
            return 0;
        }
        catch (Exception error)
        {
            if (interactive)
                MessageBox.Show(error.Message, PluginInstaller.PluginName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            else
                Console.Error.WriteLine(error);
            return 1;
        }
    }
}
