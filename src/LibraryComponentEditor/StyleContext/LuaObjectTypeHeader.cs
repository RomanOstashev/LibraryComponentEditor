using System;
using System.IO;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.StyleContext
{
    internal static class LuaObjectTypeHeader
    {
        private const string Header = "-- LCE: RengaObjectType=";
        private static readonly char[] LineBreak = { '\r', '\n' };

        internal static RengaObjectType Read(string script)
        {
            if (!script.StartsWith(Header, StringComparison.Ordinal))
                return RengaObjectType.Default;

            string id = script.Substring(Header.Length, HeaderEnd(script) - Header.Length).Trim();
            return RengaObjectType.All.FirstOrDefault(type => type.Id == id)
                ?? throw new IOException("Неизвестный тип объекта в заголовке Lua.");
        }

        internal static string Write(string script, RengaObjectType type)
        {
            string header = Header + type.Id;
            if (script.StartsWith(Header, StringComparison.Ordinal))
                return header + script.Substring(HeaderEnd(script));

            return header + LuaTextEdits.NewlineFor(script) + script;
        }

        private static int HeaderEnd(string script)
        {
            int end = script.IndexOfAny(LineBreak);
            return end < 0 ? script.Length : end;
        }
    }
}
