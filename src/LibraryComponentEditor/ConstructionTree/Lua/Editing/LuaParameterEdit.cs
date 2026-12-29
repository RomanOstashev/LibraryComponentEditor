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
            if (analysis.VisualizationDiagnostic != null)
                throw new IOException("Невозможно безопасно обновить ссылки Lua. " + analysis.VisualizationDiagnostic);

            if (analysis.UnresolvedParameterGroups?.Any(candidate => candidate == null || candidate == group) == true)
                throw new IOException("Невозможно безопасно обновить ссылки Lua: обнаружены динамические или непрозрачные обращения к параметрам. Уточните ссылки в script.lua.");

            var keys = analysis.ParameterReferences
                .Where(reference => reference.Group.Name == group && (parameter == null || reference.Parameter?.Name == parameter))
                .Select(reference => parameter == null ? reference.Group : reference.Parameter)
                .GroupBy(key => key.Start).Select(matches => matches.First()).ToArray();
            if (keys.Length == 0)
                return source;
            if (replacement == null)
                throw new IOException($"«{(parameter == null ? group : group + "." + parameter)}» используется в script.lua. "
                    + "Перед удалением измените связанные ссылки.");

            return LuaTextEdits.Apply(source, keys.SelectMany(key => Rename(key, replacement))
                .Concat(RenameLocals(analysis, group, parameter, replacement)));
        }

        private static IEnumerable<(int Start, int Length, string Text)> RenameLocals(
            LuaAnalysis analysis, string group, string parameter, string replacement)
        {
            if (analysis.LocalReferences == null)
                yield break;

            var occupied = new HashSet<string>(analysis.Identifiers, StringComparer.Ordinal);
            for (int i = 0; i < analysis.Constructions.Length; i++)
            {
                var node = analysis.Constructions[i];
                if (!node.IsParameterLocal || analysis.LocalReferences[i].Length == 0)
                    continue;
                var reference = analysis.ParameterReferences[node.Numbers[0].ParameterReference];
                string oldParameter = reference.Parameter?.Name;
                if (reference.Group.Name != group || oldParameter == null || parameter != null && parameter != oldParameter)
                    continue;

                string oldStem = LuaParameterLocals.NameStem(group, oldParameter);
                string newStem = LuaParameterLocals.NameStem(parameter == null ? replacement : group, parameter == null ? oldParameter : replacement);
                if (newStem == oldStem || !IsGeneratedName(node.Name, oldStem))
                    continue;

                string name = occupied.Add(newStem) ? newStem : LuaTextEdits.GetIndexedName(occupied, newStem + "_", 2);
                foreach (int start in analysis.LocalReferences[i])
                    yield return (start, node.Name.Length, name);
            }
        }

        private static bool IsGeneratedName(string name, string stem) => name == stem
            || name.StartsWith(stem + "_", StringComparison.Ordinal)
                && int.TryParse(name.Substring(stem.Length + 1), out int suffix) && suffix >= 2;

        private static IEnumerable<(int Start, int Length, string Text)> Rename(LuaParameterKey key, string replacement)
        {
            if (key.Dot < 0)
            {
                yield return (key.Start, key.Length, LuaTextEdits.Quote(replacement));
            }
            else if (StyleEntryNames.IsValidIdentifier(replacement) && !Keywords.Contains(replacement))
            {
                yield return (key.Start, key.Length, replacement);
            }
            else
            {
                yield return (key.Dot, 1, "");
                yield return (key.Start, key.Length, "[" + LuaTextEdits.Quote(replacement) + "]");
            }
        }
    }
}
