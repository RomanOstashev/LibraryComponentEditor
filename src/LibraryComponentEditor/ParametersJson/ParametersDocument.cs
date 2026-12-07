using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.ParametersJson
{
    internal static class ParametersDocument
    {
        internal const string FileName = "parameters.json";
        private static readonly object DocumentLock = new object();

        internal static event Action<string> Saved;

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
            using (var stream = File.OpenRead(path))
                return Read(stream);
        }

        private static XElement Read(Stream stream)
        {
            XElement document;
            using (var reader = JsonReaderWriterFactory.CreateJsonReader(stream, XmlDictionaryReaderQuotas.Max))
                document = XElement.Load(reader, LoadOptions.PreserveWhitespace);

            if ((string)document.Attribute("type") != "object")
                throw new IOException("Ожидался объект JSON в parameters.json.");
            return document;
        }

        internal static T Update<T>(string path, Func<XElement, T> update)
        {
            // Multiple LCE windows can edit different sections of the same file.
            T result;
            lock (DocumentLock)
            {
                var document = Read(path);
                result = update(document);
                Write(path, document);
            }
            Saved?.Invoke(path);
            return result;
        }

        internal static void SaveSource(string path, string original, string text)
        {
            using (var source = new MemoryStream(Encoding.UTF8.GetBytes(text)))
            {
                var document = Read(source);
                StyleTemplateFiles.ReadMetadata(document);
                StyleEntryCatalog.ValidateArrays(document);
            }

            lock (DocumentLock)
                AtomicFile.ReplaceText(path, original, text);
            Saved?.Invoke(path);
        }

        private static void Write(string path, XElement document)
        {
            AtomicFile.Replace(path, output =>
            {
                using (var writer = CreateWriter(output))
                    document.WriteTo(writer);
            });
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
