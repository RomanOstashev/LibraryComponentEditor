using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;

namespace LibraryComponentEditor.Setup
{
    internal static class RengaSdkArchive
    {
        private const string TypeLibraryEntry = "tlb/RengaCOMAPI.tlb";
        private const string UtilityEntry = "Net/Renga.NET.PluginUtility.dll";
        private const long MaximumEntryBytes = 64 * 1024 * 1024;
        internal const string SupportedRenga = "9.4.34553";
        internal const string SupportedApi = "2.51";

        internal static string DownloadUrl
        {
            get
            {
                ReadPins(out string url);
                return url;
            }
        }

        internal static void Prepare(InstallRequest request, string staging, string scratch)
        {
            var pins = ReadPins(out string sdkUrl);
            string zip = ResolveArchive(request, scratch, sdkUrl);

            var tlb = Path.Combine(scratch, "RengaCOMAPI.tlb");
            using (var archive = OpenArchive(zip))
            {
                Extract(archive, TypeLibraryEntry, tlb, pins[TypeLibraryEntry]);
                Extract(archive, UtilityEntry, Path.Combine(staging, "Renga.NET.PluginUtility.dll"), pins[UtilityEntry]);
            }

            InteropImporter.Import(tlb, scratch);
            var assemblies = Directory.GetFiles(scratch, "Interop.*.dll");
            if (!assemblies.Any(file => Path.GetFileName(file).Equals("Interop.Renga.dll", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Не удалось подготовить Interop.Renga.dll из проверенного SDK.");
            foreach (var file in assemblies)
                File.Copy(file, Path.Combine(staging, Path.GetFileName(file)));
        }

        private static string ResolveArchive(InstallRequest request, string scratch, string sdkUrl)
        {
            if (!request.Online)
            {
                if (!File.Exists(request.SdkArchive))
                    throw new FileNotFoundException("Локальный архив Renga SDK не найден: " + request.SdkArchive);
                return request.SdkArchive;
            }

            var zip = Path.Combine(scratch, "RengaSDK.zip");
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var client = new WebClient())
                    client.DownloadFile(sdkUrl, zip);
                return zip;
            }
            catch (WebException error)
            {
                throw new InvalidOperationException(
                    "Не удалось скачать SDK с " + sdkUrl +
                    ". Проверьте подключение или выберите офлайн-установку.", error);
            }
        }

        private static ZipArchive OpenArchive(string path)
        {
            try { return ZipFile.OpenRead(path); }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException("Не удалось прочитать ZIP-архив Renga SDK: архив повреждён или не поддерживается. " + path, error);
            }
            catch (IOException error)
            {
                throw new IOException("Не удалось открыть ZIP-архив Renga SDK: " + path, error);
            }
            catch (UnauthorizedAccessException error)
            {
                throw new IOException("Нет доступа к ZIP-архиву Renga SDK. Проверьте права чтения: " + path, error);
            }
        }

        private static Dictionary<string, string> ReadPins(out string sdkUrl)
        {
            var pins = new Dictionary<string, string>(StringComparer.Ordinal);
            using (var stream = typeof(RengaSdkArchive).Assembly.GetManifestResourceStream("RengaSdkPins.txt"))
            using (var reader = new StreamReader(stream))
            {
                sdkUrl = reader.ReadLine();
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var fields = line.Split(new[] { ' ' }, 2);
                    if (fields.Length != 2 || fields[0].Length == 0 || fields[1].Length != 64 ||
                        !fields[1].All(Uri.IsHexDigit) || pins.ContainsKey(fields[0]))
                        throw new InvalidDataException("Некорректный список контрольных сумм Renga SDK.");
                    pins.Add(fields[0], fields[1]);
                }
            }

            if (!Uri.TryCreate(sdkUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps ||
                pins.Count != 2 || !pins.ContainsKey(TypeLibraryEntry) || !pins.ContainsKey(UtilityEntry))
                throw new InvalidDataException("Некорректный манифест Renga SDK.");
            return pins;
        }

        private static void Extract(ZipArchive archive, string entry, string path, string expected)
        {
            var matches = archive.Entries.Where(candidate => candidate.FullName == entry).Take(2).ToArray();
            if (matches.Length != 1)
                throw new InvalidDataException(matches.Length == 0
                    ? "В архиве Renga SDK отсутствует " + entry
                    : "В архиве Renga SDK несколько файлов с именем " + entry);

            // Never extract arbitrary names. Bound even an incorrectly declared compressed entry.
            var file = matches[0];
            if (file.Length <= 0 || file.Length > MaximumEntryBytes)
                throw new InvalidDataException("Некорректный размер файла Renga SDK: " + entry);
            try
            {
                using (var input = file.Open())
                using (var output = File.Create(path))
                {
                    var buffer = new byte[81920];
                    long total = 0;
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        total += count;
                        if (total > MaximumEntryBytes || total > file.Length)
                            throw new InvalidDataException("Некорректный размер файла: " + entry);
                        output.Write(buffer, 0, count);
                    }
                    if (total != file.Length)
                        throw new InvalidDataException("Неполный файл: " + entry);
                }
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException("Повреждённый ZIP-архив Renga SDK: " + entry, error);
            }
            using (var hash = SHA256.Create())
            using (var input = File.OpenRead(path))
            {
                var actual = string.Concat(hash.ComputeHash(input).Select(b => b.ToString("x2")));
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(
                        "Контрольная сумма не совпадает. Используйте официальный SDK " + SupportedApi +
                        " для Renga " + SupportedRenga + ": " + entry);
            }
        }
    }
}
