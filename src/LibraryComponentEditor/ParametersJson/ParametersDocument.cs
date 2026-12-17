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

        internal static T Update<T>(string path, Func<XElement, T> update, Action<string, string> committed,
            TemplateScriptEdit script = null)
        {
            // Multiple LCE windows can edit different sections of the same file.
            T result;
            string before;
            string after;
            lock (DocumentLock)
            {
                before = File.ReadAllText(path);
                var document = ReadText(before);
                result = update(document);
                after = Serialize(document);
                if (before != after)
                {
                    if (script == null)
                        AtomicFile.ReplaceText(path, before, after);
                    else
                        AtomicFile.ReplaceWithScript(path, before, after, script);
                }
            }
            if (before != after)
                committed?.Invoke(before, after);
            Saved?.Invoke(path);
            return result;
        }

        internal static void SaveSource(string path, string original, string text)
        {
            ReadSource(text);

            lock (DocumentLock)
                AtomicFile.ReplaceText(path, original, text);
            Saved?.Invoke(path);
        }

        internal static void SaveWithScript(string path, string original, string text, TemplateScriptEdit script)
        {
            ReadSource(text);

            lock (DocumentLock)
                AtomicFile.ReplaceWithScript(path, original, text, script);
            Saved?.Invoke(path);
        }

        internal static XElement ReadSource(string text)
        {
            var document = ReadText(text);
            StyleTemplateFiles.GetMetadataBlock(document);
            StyleEntryCatalog.ValidateArrays(document);
            return document;
        }

        private static XElement ReadText(string text)
        {
            using (var source = new MemoryStream(Encoding.UTF8.GetBytes(text)))
                return Read(source);
        }

        private static string Serialize(XElement document)
        {
            using (var output = new MemoryStream())
            {
                using (var writer = CreateWriter(output))
                    document.WriteTo(writer);
                output.Position = 0;
                using (var reader = new StreamReader(output))
                    return reader.ReadToEnd();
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
