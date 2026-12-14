using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static class LuaParameterEdit
    {
        private static readonly HashSet<string> Keywords = new HashSet<string>((
            "and break do else elseif end false for function goto if in local nil not or repeat return then true until while"
        ).Split(' '), StringComparer.Ordinal);

        internal static string Apply(string source, LuaAnalysis analysis, string group, string parameter, string replacement)
        {
            if (analysis.Diagnostic != null)
                throw new IOException("Сначала исправьте ошибки Lua. " + analysis.Diagnostic);

            var keys = analysis.ParameterReferences
                .Where(reference => reference.Group.Name == group && (parameter == null || reference.Parameter?.Name == parameter))
                .Select(reference => parameter == null ? reference.Group : reference.Parameter)
                .GroupBy(key => key.Start).Select(matches => matches.First()).ToArray();
            if (keys.Length == 0)
                return source;
            if (replacement == null)
                throw new IOException($"«{(parameter == null ? group : group + "." + parameter)}» используется в script.lua. "
                    + "Перед удалением измените связанные ссылки.");

            return LuaTextEdits.Apply(source, keys.SelectMany(key => Rename(key, replacement)));
        }

        private static IEnumerable<(int Start, int Length, string Text)> Rename(LuaParameterKey key, string replacement)
        {
            if (key.Dot < 0)
            {
                yield return (key.Start, key.Length, Quote(replacement));
            }
            else if (StyleEntryCatalog.IsValidIdentifier(replacement) && !Keywords.Contains(replacement))
            {
                yield return (key.Start, key.Length, replacement);
            }
            else
            {
                yield return (key.Dot, 1, "");
                yield return (key.Start, key.Length, "[" + Quote(replacement) + "]");
            }
        }

        private static string Quote(string text) => "\"" + text + "\"";
    }
}
