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

            string stem = NameStem(option.Group, option.Name);
            name = _occupied.Add(stem) ? stem : LuaTextEdits.GetIndexedName(_occupied, stem + "_", 2);
            _names.Add(key, name);
            _declarations.Add($"local {name} = {ParameterFormula.Reference(option)}");
            return name;
        }

        internal static string NameStem(string group, string parameter)
        {
            string stem = IdentifierPart(group) + "_" + IdentifierPart(parameter);
            return stem[0] >= '0' && stem[0] <= '9' ? "_" + stem : stem;
        }

        private static string IdentifierPart(string value) => new string(value.Select(character =>
            character >= 'A' && character <= 'Z' || character >= 'a' && character <= 'z'
                || character >= '0' && character <= '9' ? character : '_').ToArray());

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
