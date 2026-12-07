using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Xml.Linq;

namespace LibraryComponentEditor.ParametersJson
{
    internal static class StyleTemplateFiles
    {
        private const string ScriptFileName = "script.lua";

        internal static string GetScriptPath(string parametersPath)
        {
            string folder = Path.GetDirectoryName(parametersPath);
            string script = Path.Combine(folder, ScriptFileName);
            string legacy = Path.Combine(folder, "sctipt.lua");
            return !File.Exists(script) && File.Exists(legacy) ? legacy : script;
        }

        internal static StyleMetadata ReadMetadata(string path) => ReadMetadata(ParametersDocument.Read(path));

        internal static StyleMetadata ReadMetadata(XElement document)
        {
            var block = document.Element("metadata");
            if (block != null && (string)block.Attribute("type") != "object")
                throw new IOException("Ожидался объект metadata в parameters.json.");

            return new StyleMetadata
            {
                DefaultName = (string)block?.Element("defaultName") ?? "",
                Description = (string)block?.Element("description") ?? "",
                Version = (string)block?.Element("version") ?? "",
                Author = (string)block?.Element("author") ?? ""
            };
        }

        public static string Create(string folder, StyleMetadata metadata)
        {
            string parametersPath = Path.Combine(folder, ParametersDocument.FileName);
            string scriptPath = Path.Combine(folder, ScriptFileName);

            // Keep the first file locked until both files have been created.
            var parameters = OpenNew(parametersPath);
            bool createdScript = false;
            try
            {
                using (parameters)
                {
                    var template = new TemplateParameters { Metadata = metadata };
                    using (var writer = ParametersDocument.CreateWriter(parameters))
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
            ParametersDocument.Update(path, document =>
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

                ParametersDocument.SetField(block, "defaultName", metadata.DefaultName);
                ParametersDocument.SetField(block, "description", metadata.Description);
                ParametersDocument.SetField(block, "version", metadata.Version);
                ParametersDocument.SetField(block, "author", metadata.Author);
                return document;
            });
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
