using System;
using System.IO;

namespace LibraryComponentEditor.Setup
{
    internal sealed class InstallRequest
    {
        private InstallRequest(string location, bool online, string sdkArchive)
        {
            if (string.IsNullOrWhiteSpace(location))
                throw new ArgumentException("Укажите папку установки Renga.");
            if (!online && string.IsNullOrWhiteSpace(sdkArchive))
                throw new ArgumentException("Укажите локальный ZIP-архив Renga SDK.");
            Location = location;
            Online = online;
            if (!online)
            {
                sdkArchive = Path.GetFullPath(sdkArchive);
                if (sdkArchive.StartsWith(@"\\", StringComparison.Ordinal) ||
                    new DriveInfo(Path.GetPathRoot(sdkArchive)).DriveType == DriveType.Network)
                    throw new ArgumentException("Для офлайн-установки выберите ZIP-архив на локальном диске, а не в сетевой папке.");
            }
            SdkArchive = sdkArchive;
        }

        internal string Location { get; }
        internal bool Online { get; }
        internal string SdkArchive { get; }

        internal static InstallRequest FromOnline(string location) =>
            new InstallRequest(location, true, null);

        internal static InstallRequest FromArchive(string location, string sdkArchive) =>
            new InstallRequest(location, false, sdkArchive);

        internal const string Usage =
            "Setup.exe --install \"папка Renga\" --online\n" +
            "Setup.exe --install \"папка Renga\" --sdk-zip \"архив Renga SDK.zip\"";

        internal static InstallRequest Parse(string[] args)
        {
            if (args.Length >= 3 && args[0] == "--install")
            {
                if (args.Length == 3 && args[2] == "--online")
                    return FromOnline(args[1]);
                if (args.Length == 4 && args[2] == "--sdk-zip")
                    return FromArchive(args[1], args[3]);
            }
            throw new ArgumentException("Явно выберите режим установки.\n" + Usage);
        }
    }
}
