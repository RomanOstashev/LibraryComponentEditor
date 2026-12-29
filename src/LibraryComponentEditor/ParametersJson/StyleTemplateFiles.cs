using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Xml.Linq;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.StyleContext;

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

        internal static StyleTemplate Load(string folder)
        {
            string parametersPath = Path.GetFullPath(Path.Combine(folder, ParametersDocument.FileName));
            string scriptPath = GetScriptPath(parametersPath);
            string parameters = ReadFile(parametersPath);
            StyleMetadata metadata;
            try
            {
                metadata = ReadMetadata(ParametersDocument.ReadSource(parameters));
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                throw new IOException($"«{parametersPath}». {error.Message}", error);
            }
            return new StyleTemplate(parametersPath, parameters, scriptPath, ReadFile(scriptPath), metadata);
        }

        private static string ReadFile(string path)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                throw new IOException($"«{path}». {error.Message}", error);
            }
        }

        internal static StyleMetadata ReadMetadata(string path) => ReadMetadata(ParametersDocument.Read(path));

        private static StyleMetadata ReadMetadata(XElement document)
        {
            var block = GetMetadataBlock(document);
            return new StyleMetadata
            {
                DefaultName = (string)block?.Element("defaultName") ?? "",
                Description = (string)block?.Element("description") ?? "",
                Version = (string)block?.Element("version") ?? "",
                Author = (string)block?.Element("author") ?? ""
            };
        }

        internal static XElement GetMetadataBlock(XElement document)
        {
            var block = document.Element("metadata");
            if (block != null && (string)block.Attribute("type") != "object")
                throw new IOException("Ожидался объект metadata в parameters.json.");
            return block;
        }

        internal static string Create(string folder, StyleMetadata metadata, RengaObjectType objectType)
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
                    using (var script = OpenNew(scriptPath))
                    {
                        createdScript = true;
                        using (var writer = new StreamWriter(script))
                            writer.Write(LuaObjectTypeHeader.Write("", objectType));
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

        internal static StyleMetadata UpdateMetadata(string path, StyleMetadata expected, StyleMetadata proposed,
            Action<string, string> committed)
        {
            return ParametersDocument.Update(path, document =>
            {
                var block = GetMetadataBlock(document);
                var fields = new[]
                {
                    (Key: "defaultName", Expected: expected.DefaultName, Proposed: proposed.DefaultName),
                    (Key: "description", Expected: expected.Description, Proposed: proposed.Description),
                    (Key: "version", Expected: expected.Version, Proposed: proposed.Version),
                    (Key: "author", Expected: expected.Author, Proposed: proposed.Author)
                };
                foreach (var field in fields)
                {
                    if (field.Expected == field.Proposed)
                        continue;
                    string current = (string)block?.Element(field.Key) ?? "";
                    if (current != field.Expected && current != field.Proposed)
                        throw new IOException($"Поле метаданных «{field.Key}» изменилось на диске. Перечитайте шаблон.");
                    if (current == field.Proposed)
                        continue;
                    if (block == null)
                    {
                        block = new XElement("metadata", new XAttribute("type", "object"));
                        document.AddFirst(block);
                    }
                    ParametersDocument.SetField(block, field.Key, field.Proposed);
                }
                return ReadMetadata(document);
            }, committed);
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

    internal sealed class StyleTemplate
    {
        internal StyleTemplate(string parametersPath, string parameters, string scriptPath, string script, StyleMetadata metadata)
        {
            ParametersPath = parametersPath;
            Parameters = parameters;
            ScriptPath = scriptPath;
            Script = script;
            Metadata = metadata;
        }

        internal string ParametersPath { get; }
        internal string Parameters { get; }
        internal string ScriptPath { get; }
        internal string Script { get; }
        internal StyleMetadata Metadata { get; }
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
