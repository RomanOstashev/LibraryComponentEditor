using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed class ParameterFormula
    {
        private static readonly Regex Label = new Regex(@"^[\p{L}\p{N}_ ]+$");
        private static readonly ConditionalWeakTable<IReadOnlyList<StyleParameterOption>, ParameterFormula> Cache =
            new ConditionalWeakTable<IReadOnlyList<StyleParameterOption>, ParameterFormula>();

        private readonly Dictionary<string, StyleParameterOption> _paths;
        private readonly Dictionary<(string Group, string Name), string> _display;
        private readonly Regex _matches;

        private ParameterFormula(IReadOnlyList<StyleParameterOption> options)
        {
            var names = options.ToLookup(option => (option.GroupLabel, option.Label));
            _display = options.ToDictionary(option => (option.Group, option.Name), option =>
                Label.IsMatch(option.GroupLabel) && Label.IsMatch(option.Label) && names[(option.GroupLabel, option.Label)].Count() == 1
                    ? option.GroupLabel + "." + option.Label : Reference(option));
            _paths = options.ToDictionary(option => _display[(option.Group, option.Name)], StringComparer.Ordinal);

            if (_paths.Count != 0)
            {
                string paths = string.Join("|", _paths.Keys.OrderByDescending(path => path.Length).Select(Regex.Escape));
                // Skip Lua string literals when searching for display names.
                const string strings = @"(?:""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')";
                _matches = new Regex($@"(?<![\w.])(?:{paths})(?![\w.])|{strings}");
            }
        }

        internal static string Reference(StyleParameterOption option) =>
            $"Style.GetParameterValues()[{LuaTextEdits.Quote(option.Group)}][{LuaTextEdits.Quote(option.Name)}]";

        internal static string DisplayPath(StyleParameterOption option, IReadOnlyList<StyleParameterOption> options) =>
            For(options)._display.TryGetValue((option.Group, option.Name), out string path) ? path : Reference(option);

        internal static string ToLua(string expression, IReadOnlyList<StyleParameterOption> options) =>
            LuaTextEdits.Apply(expression, For(options).ReferencesIn(expression)
                .Select(match => (match.Start, match.Length, Reference(match.Option))));

        internal static ParameterFormula For(IReadOnlyList<StyleParameterOption> options) =>
            Cache.GetValue(options, list => new ParameterFormula(list));

        internal IEnumerable<(int Start, int Length, StyleParameterOption Option)> ReferencesIn(string text)
        {
            if (_matches == null)
                yield break;
            foreach (Match match in _matches.Matches(text))
                if (_paths.TryGetValue(match.Value, out var option))
                    yield return (match.Index, match.Length, option);
        }
    }
}
