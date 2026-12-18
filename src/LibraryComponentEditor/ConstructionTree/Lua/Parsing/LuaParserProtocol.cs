using System;
using System.Text;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    // A base64 line preserves arbitrary Lua text and serialized diagnostics on the same pipe.
    internal static class LuaParserProtocol
    {
        internal static string EncodeSource(string source) => Convert.ToBase64String(Encoding.UTF8.GetBytes(source));
        internal static string DecodeSource(string line) => Encoding.UTF8.GetString(Convert.FromBase64String(line));

        internal static string EncodeAnalysis(LuaAnalysis analysis) => Convert.ToBase64String(analysis.Serialize());
        internal static LuaAnalysis DecodeAnalysis(string line) => LuaAnalysis.Deserialize(Convert.FromBase64String(line));
    }
}
