using System;
using System.IO;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.Stdl
{
    internal sealed class StdlSourceSnapshot : IDisposable
    {
        private readonly StdlScratchDirectory _directory;
        internal string ParametersPath { get; }
        internal string ScriptPath { get; }
        internal StdlSourceStamp Stamp { get; }

        internal StdlSourceSnapshot(string parametersPath, string scriptPath)
        {
            _directory = new StdlScratchDirectory("LCE-stdl-");
            ParametersPath = Path.Combine(_directory.Path, "parameters.json");
            ScriptPath = Path.Combine(_directory.Path, "script.lua");
            try
            {
                AtomicFile.CopySavedPair(parametersPath, scriptPath, ParametersPath, ScriptPath);
                Stamp = new StdlSourceStamp(parametersPath, scriptPath, ParametersPath, ScriptPath);
            }
            catch
            {
                _directory.Dispose();
                throw;
            }
        }

        public void Dispose() => _directory.Dispose();
    }
}
