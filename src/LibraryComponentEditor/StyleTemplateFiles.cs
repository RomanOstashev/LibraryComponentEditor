using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace LibraryComponentEditor
{
    internal static class StyleTemplateFiles
    {
        private static readonly object DocumentLock = new object();

        public static string Create(string folder, StyleMetadata metadata)
        {
            string parametersPath = Path.Combine(folder, "parameters.json");
            string scriptPath = Path.Combine(folder, "sctipt.lua");

            // Keep the first file locked until both files have been created.
            var parameters = OpenNew(parametersPath);
            bool createdScript = false;
            try
            {
                using (parameters)
                {
                    var template = new TemplateParameters { Metadata = metadata };
                    using (var writer = JsonReaderWriterFactory.CreateJsonWriter(parameters, Encoding.UTF8,
                        ownsStream: false, indent: true))
                    {
                        new DataContractJsonSerializer(typeof(TemplateParameters)).WriteObject(writer, template);
                    }
                    using (OpenNew(scriptPath))
                    {
                        createdScript = true;
                    }
                }
            }
            catch
            {
                if (createdScript)
                    File.Delete(scriptPath);
                File.Delete(parametersPath);
                throw;
            }
            return parametersPath;
        }

        public static void UpdateMetadata(string path, StyleMetadata metadata)
        {
            UpdateDocument(path, document =>
            {
                var block = document.Element("metadata");
                if (block == null)
                {
                    block = new XElement("metadata", new XAttribute("type", "object"));
                    document.AddFirst(block);
                }
                else if ((string)block.Attribute("type") != "object")
                {
                    throw new IOException("Ожидался объект metadata в parameters.json.");
                }

                SetField(block, "defaultName", metadata.DefaultName);
                SetField(block, "description", metadata.Description);
                SetField(block, "version", metadata.Version);
                SetField(block, "author", metadata.Author);
            });
        }

        internal static XElement ReadDocument(string path)
        {
            XElement document;
            using (var stream = File.OpenRead(path))
            using (var reader = JsonReaderWriterFactory.CreateJsonReader(stream, XmlDictionaryReaderQuotas.Max))
                document = XElement.Load(reader, LoadOptions.PreserveWhitespace);

            if ((string)document.Attribute("type") != "object")
                throw new IOException("Ожидался объект JSON в parameters.json.");
            return document;
        }

        internal static void UpdateDocument(string path, Action<XElement> update)
        {
            // Multiple LCE windows can edit different sections of the same file.
            lock (DocumentLock)
            {
                var document = ReadDocument(path);
                update(document);
                WriteDocument(path, document);
            }
        }

        private static void WriteDocument(string path, XElement document)
        {
            // Write next to the destination so a failed write leaves the original intact.
            string temporary = Path.Combine(Path.GetDirectoryName(path), $".lce-{Guid.NewGuid():N}.tmp");
            var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output)
                using (var writer = JsonReaderWriterFactory.CreateJsonWriter(output, Encoding.UTF8,
                    ownsStream: false, indent: true))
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

        private static FileStream OpenNew(string path)
        {
            try
            {
                return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (IOException error) when (File.Exists(path) || Directory.Exists(path))
            {
                throw new IOException($"Имя «{Path.GetFileName(path)}» уже занято. Выберите другую папку.", error);
            }
        }

        [DataContract]
        private sealed class TemplateParameters
        {
            [DataMember(Name = "metadata", Order = 0)] public StyleMetadata Metadata;
            [DataMember(Name = "styleParameters", Order = 1)] public object[] StyleParameters = Array.Empty<object>();
            [DataMember(Name = "ports", Order = 2)] public object[] Ports = Array.Empty<object>();
        }
    }

    [DataContract]
    internal sealed class StyleMetadata
    {
        [DataMember(Name = "defaultName", Order = 0)] public string DefaultName;
        [DataMember(Name = "description", Order = 1)] public string Description = "";
        [DataMember(Name = "version", Order = 2)] public string Version = "1.0.0";
        [DataMember(Name = "author", Order = 3)] public string Author = Environment.UserName;
    }
}
