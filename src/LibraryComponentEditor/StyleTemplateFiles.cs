using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace LibraryComponentEditor
{
    internal static class StyleTemplateFiles
    {
        public static void Create(string folder, string name)
        {
            var template = new
            {
                metadata = new { defaultName = name, description = "", version = "1.0.0", author = "" },
                styleParameters = Array.Empty<object>(),
                ports = Array.Empty<object>()
            };
            var json = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(template));
            string parametersPath = Path.Combine(folder, "parameters.json");
            string scriptPath = Path.Combine(folder, "sctipt.lua");

            // Keep the first file locked until both files have been created.
            var parameters = OpenNew(parametersPath);
            bool createdScript = false;
            try
            {
                using (parameters)
                {
                    parameters.Write(json, 0, json.Length);
                    parameters.Flush();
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
    }
}
