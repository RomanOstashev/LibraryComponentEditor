using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace LibraryComponentEditor
{
    internal static class StyleTemplateFiles
    {
        public static void Create(string folder, string name)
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
                    var template = new TemplateParameters { Metadata = new StyleMetadata { DefaultName = name } };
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

        [DataContract]
        private sealed class StyleMetadata
        {
            [DataMember(Name = "defaultName", Order = 0)] public string DefaultName;
            [DataMember(Name = "description", Order = 1)] public string Description = "";
            [DataMember(Name = "version", Order = 2)] public string Version = "1.0.0";
            [DataMember(Name = "author", Order = 3)] public string Author = "";
        }
    }
}
