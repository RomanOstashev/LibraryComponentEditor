using System;
using System.Windows.Forms;
using LibraryComponentEditor.Setup;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool interactive = args.Length == 0;
        try
        {
            if (!interactive)
            {
                if (args.Length == 1 && args[0] == "--help")
                    Console.WriteLine(InstallRequest.Usage);
                else
                {
                    var warning = PluginInstaller.Install(InstallRequest.Parse(args));
                    if (!string.IsNullOrEmpty(warning))
                        Console.Error.WriteLine(warning);
                }
                return 0;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var icon = SetupBrand.LoadIcon())
            using (var window = new SetupWindow(icon))
            {
                Application.Run(window);
                return window.ExitCode;
            }
        }
        catch (Exception error)
        {
            if (interactive)
            {
                using (var icon = SetupBrand.LoadIcon())
                    SetupNotice.Show(null, icon, "Ошибка установки", error.Message);
            }
            else
                Console.Error.WriteLine(error);
            return 1;
        }
    }
}
