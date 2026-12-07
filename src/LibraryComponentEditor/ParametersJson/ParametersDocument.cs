using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace LibraryComponentEditor.ParametersJson
{
    internal static class ParametersDocument
    {
        internal const string FileName = "parameters.json";
        private static readonly object DocumentLock = new object();

        internal static bool IsFileError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is XmlException;
        }

        internal static XmlDictionaryWriter CreateWriter(Stream stream)
        {
            return JsonReaderWriterFactory.CreateJsonWriter(stream, Encoding.UTF8, ownsStream: false, indent: true);
        }

        internal static XElement Read(string path)
        {
            XElement document;
            using (var stream = File.OpenRead(path))
            using (var reader = JsonReaderWriterFactory.CreateJsonReader(stream, XmlDictionaryReaderQuotas.Max))
                document = XElement.Load(reader, LoadOptions.PreserveWhitespace);

            if ((string)document.Attribute("type") != "object")
                throw new IOException("Ожидался объект JSON в parameters.json.");
            return document;
        }

        internal static T Update<T>(string path, Func<XElement, T> update)
        {
            // Multiple LCE windows can edit different sections of the same file.
            lock (DocumentLock)
            {
                var document = Read(path);
                T result = update(document);
                Write(path, document);
                return result;
            }
        }

        private static void Write(string path, XElement document)
        {
            // Write next to the destination so a failed write leaves the original intact.
            string temporary = Path.Combine(Path.GetDirectoryName(path), $".lce-{Guid.NewGuid():N}.tmp");
            var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output)
                using (var writer = CreateWriter(output))
                    document.WriteTo(writer);

                File.Replace(temporary, path, null);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        internal static void SetField(XElement block, string key, string value, string type = "string")
        {
            var previous = block.Element(key);
            if (value == null)
            {
                previous?.Remove();
                return;
            }
            var field = new XElement(key, new XAttribute("type", type), value);
            if (previous == null)
                block.Add(field);
            else
                previous.ReplaceWith(field);
        }
    }
}
