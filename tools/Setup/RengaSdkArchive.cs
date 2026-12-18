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
        internal static void Prepare(string staging, string scratch)
        {
            var pins = ReadPins(out string sdkUrl);
            var zip = Path.Combine(scratch, "RengaSDK.zip");
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            using (var client = new WebClient())
                client.DownloadFile(sdkUrl, zip);

            const string typeLibraryEntry = "tlb/RengaCOMAPI.tlb";
            const string utilityEntry = "Net/Renga.NET.PluginUtility.dll";
            var tlb = Path.Combine(scratch, "RengaCOMAPI.tlb");
            using (var archive = ZipFile.OpenRead(zip))
            {
                Extract(archive, typeLibraryEntry, tlb, pins[typeLibraryEntry]);
                Extract(archive, utilityEntry, Path.Combine(staging, "Renga.NET.PluginUtility.dll"), pins[utilityEntry]);
            }
            InteropImporter.Import(tlb, scratch);
            foreach (var file in Directory.GetFiles(scratch, "Interop.*.dll"))
                File.Copy(file, Path.Combine(staging, Path.GetFileName(file)));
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
                    if (fields.Length != 2 || fields[0].Length == 0 || fields[1].Length != 64)
                        throw new InvalidDataException("Некорректный список контрольных сумм Renga SDK.");
                    pins.Add(fields[0], fields[1]);
                }
            }
            return pins;
        }

        private static void Extract(ZipArchive archive, string entry, string path, string expected)
        {
            var file = archive.GetEntry(entry) ?? throw new InvalidDataException("В архиве Renga SDK отсутствует " + entry);
            file.ExtractToFile(path);
            using (var hash = SHA256.Create())
            using (var input = File.OpenRead(path))
            {
                var actual = string.Concat(hash.ComputeHash(input).Select(b => b.ToString("x2")));
                if (actual != expected)
                    throw new InvalidDataException("Версия файла Renga SDK не совпадает с версией для Renga 9.4.34553: " + entry);
            }
        }
    }
}
