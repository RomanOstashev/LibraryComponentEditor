using System;
using System.IO;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.Stdl
{
    internal sealed class StdlScratchDirectory : IDisposable
    {
        internal string Path { get; }

        internal StdlScratchDirectory(string prefix, string parent = null)
        {
            Path = System.IO.Path.Combine(parent ?? System.IO.Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public void Dispose()
        {
            try { Directory.Delete(Path, true); }
            catch (Exception error) when (FileErrors.IsExpected(error)) { }
        }
    }
}
