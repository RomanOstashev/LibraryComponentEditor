using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        private string[] ResolveBlockExpressions(StyleParameterOption[] bindings, string[] formulas,
            LuaParameterLocals locals, int offset, ref string error)
        {
            var references = bindings.Select(locals.GetOrDeclare).ToArray();
            if (formulas == null)
                return references;

            for (int i = 0; i < formulas.Length; i++)
            {
                if (formulas[i] == null)
                    continue;
                references[i] = PrepareFormula(formulas[i], locals, offset, ref error);
                if (references[i] == null)
                    return null;
            }
            return references;
        }

        private string PrepareFormula(string formula, LuaParameterLocals locals, int offset, ref string error)
        {
            const string prefix = "local formula = ";
            string expression = "(" + formula.Trim() + ")";
            string source = prefix + expression;
            var analysis = _parser.Analyze(source);
            var node = analysis.Constructions.Length == 1 ? analysis.Constructions[0] : null;
            if (analysis.Diagnostic != null || node?.Operation != "number" || node.Start != 0 || node.Length != source.Length)
            {
                error = analysis.Diagnostic ?? "В формуле доступны числа, ссылки, арифметика, math.pi, math.min и math.max.";
                return null;
            }
            if (node.Comments.Length != 0)
            {
                error = "Введите одно выражение Lua без комментариев.";
                return null;
            }

            var edits = new List<(int Start, int Length, string Text)>();
            foreach (var name in node.Numbers[0].Leaves.Where(leaf => leaf.Unresolved != null))
            {
                if (_snapshot.Analysis.Constructions.Any(entry => entry.Start < offset && entry.Name == name.Unresolved))
                    continue;
                var matches = _parameters?.LengthOptions.Where(option => option.Name == name.Unresolved).Take(2).ToArray();
                if (matches?.Length == 1)
                    edits.Add((name.Start - prefix.Length, name.Length, locals.GetOrDeclare(matches[0])));
                else if (matches?.Length > 1)
                {
                    error = $"Имя «{name.Unresolved}» есть в нескольких группах. Укажите ссылку с именем группы.";
                    return null;
                }
            }
            return LuaTextEdits.Apply(expression, edits);
        }

        internal Change PrepareFreeze(string source, Guid id, int field, out string error)
        {
            error = "Выберите связанную величину или формулу с корректным рабочим значением.";
            var entry = IsCurrent(source) ? _snapshot.EditableEntryFor(id) : null;
            if (!IsBlock(entry) || field < 0 || field >= entry.Numbers.Length)
                return null;
            var number = entry.Numbers[field];
            var values = GetBlockValues(id);
            if (number.CanEditLiteral || number.Length == 0 || values == null)
                return null;

            string text = LuaTextEdits.Apply(source, new[] {
                (number.Start, number.Length, LuaTextEdits.FormatNumber(values[field]))
            });
            var analysis = _parser.Analyze(text);
            if (analysis.Diagnostic != null)
            {
                error = analysis.Diagnostic;
                return null;
            }
            var snapshot = CreateSnapshot(analysis);
            int index = Array.FindIndex(analysis.Constructions, item => item.Name == entry.Name && IsBlock(item));
            var proposed = index >= 0 ? snapshot.Values.GetBlock(index) : null;
            return proposed != null && proposed.SequenceEqual(values)
                ? new Change(text, snapshot, entry.Name, proposed) : null;
        }
    }
}
