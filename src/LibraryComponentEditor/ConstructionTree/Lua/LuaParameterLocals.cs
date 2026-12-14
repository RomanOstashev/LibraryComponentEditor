using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed class LuaParameterLocals
    {
        private readonly HashSet<string> _occupied;
        private readonly Dictionary<(string Group, string Name), string> _names =
            new Dictionary<(string, string), string>();
        private readonly List<string> _declarations = new List<string>();
        private readonly int _insertAt;

        internal LuaParameterLocals(LuaAnalysis analysis, int targetOffset, int scopeOffset)
        {
            _occupied = new HashSet<string>(analysis.Identifiers, StringComparer.Ordinal);
            _insertAt = Math.Min(targetOffset, Math.Max(analysis.ParameterInsertionOffset, scopeOffset));

            var visibleDeclarations = analysis.Constructions.Where(entry => !entry.IsFragment
                && entry.Start >= scopeOffset && entry.Start < targetOffset)
                .GroupBy(entry => entry.Name, StringComparer.Ordinal).Select(group => group.Last());
            foreach (var entry in visibleDeclarations.Where(entry => entry.IsParameterLocal))
            {
                var reference = FindReference(analysis, entry.Numbers[0]);
                _names[(reference.Group.Name, reference.Parameter.Name)] = entry.Name;
            }
        }

        internal string GetOrDeclare(StyleParameterOption option)
        {
            if (option == null)
                return null;

            var key = (option.Group, option.Name);
            if (_names.TryGetValue(key, out string name))
                return name;

            name = LuaTextEdits.GetIndexedName(_occupied, "parameter_", 1);
            _names.Add(key, name);
            _declarations.Add($"local {name} = Style.GetParameterValues()[{LuaTextEdits.Quote(key.Group)}][{LuaTextEdits.Quote(key.Name)}]");
            return name;
        }

        internal string InsertDeclarations(string source) => source == null || _declarations.Count == 0
            ? source : LuaTextEdits.InsertLines(source, _insertAt, _declarations);

        internal static LuaParameterReference FindReference(LuaAnalysis analysis, LuaNumber number, bool includeConverted = false)
        {
            while (includeConverted || !number.ToRadians)
            {
                if (number.ParameterReference >= 0)
                    return analysis.ParameterReferences[number.ParameterReference];
                if (number.Dependency < 0)
                    break;
                number = analysis.Constructions[number.Dependency].Numbers[0];
            }
            return null;
        }
    }
}
