using System;
using System.IO;
using System.Linq;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.Stdl
{
    internal sealed class StdlSourceStamp
    {
        private readonly string _parametersPath;
        private readonly string _scriptPath;
        private readonly byte[] _parametersHash;
        private readonly byte[] _scriptHash;

        internal StdlSourceStamp(string parameters, string script, string copiedParameters, string copiedScript)
        {
            _parametersPath = parameters;
            _scriptPath = script;
            using (var json = File.OpenRead(copiedParameters))
            using (var lua = File.OpenRead(copiedScript))
            {
                _parametersHash = ContentHash.Sha256(json);
                _scriptHash = ContentHash.Sha256(lua);
            }
        }

        internal bool MatchesCurrent()
        {
            try
            {
                // Both files remain stable for the comparison, including the byte encoding.
                using (var json = File.Open(_parametersPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var lua = File.Open(_scriptPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    return _parametersHash.SequenceEqual(ContentHash.Sha256(json)) && _scriptHash.SequenceEqual(ContentHash.Sha256(lua));
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                return false;
            }
        }
    }
}
