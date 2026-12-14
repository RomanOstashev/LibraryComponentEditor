using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static class ParameterFormula
    {
        private static readonly Regex Label = new Regex(@"^[\p{L}\p{N}_ ]+$");

        internal static string Reference(StyleParameterOption option) =>
            $"Style.GetParameterValues()[{LuaTextEdits.Quote(option.Group)}][{LuaTextEdits.Quote(option.Name)}]";

        internal static string DisplayPath(StyleParameterOption option, IReadOnlyList<StyleParameterOption> options) =>
            Label.IsMatch(option.GroupLabel) && Label.IsMatch(option.Label)
                && options.Count(other => other.GroupLabel == option.GroupLabel && other.Label == option.Label) == 1
                ? option.GroupLabel + "." + option.Label
                : Reference(option);

        internal static string ToLua(string expression, IReadOnlyList<StyleParameterOption> options)
        {
            var paths = options.Select(option => (Path: DisplayPath(option, options), Option: option))
                .Where(entry => entry.Path != Reference(entry.Option))
                .ToDictionary(entry => entry.Path, entry => Reference(entry.Option), StringComparer.Ordinal);
            if (paths.Count == 0)
                return expression;

            string names = string.Join("|", paths.Keys.OrderByDescending(path => path.Length).Select(Regex.Escape));
            // Preserve quoted Lua keys in references already entered with technical names.
            const string strings = @"(?:""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')";
            return Regex.Replace(expression, $@"{strings}|(?<![\w.])(?:{names})(?![\w.])",
                match => paths.TryGetValue(match.Value, out string reference) ? reference : match.Value);
        }
    }
}
