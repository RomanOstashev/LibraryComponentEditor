using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        private string[] ResolvePrimitiveExpressions(StyleParameterOption[] bindings, string[] formulas,
            LuaParameterLocals locals, int offset, ref string error, string operation = null)
        {
            var references = bindings.Select(locals.GetOrDeclare).ToArray();
            if (formulas == null)
                return references;

            for (int i = 0; i < formulas.Length; i++)
            {
                if (formulas[i] == null)
                    continue;
                references[i] = PrepareFormula(formulas[i], locals, offset, ref error, LuaPrimitiveSignatures.IsRotationExpression(operation, i));
                if (references[i] == null)
                    return null;
            }
            return references;
        }

        private string PrepareFormula(string formula, LuaParameterLocals locals, int offset, ref string error, bool rotationExpression)
        {
            const string prefix = "local formula = ";
            string expression = "(" + formula.Trim() + ")";
            string source = prefix + expression;
            var analysis = _parser.Analyze(source);
            var node = analysis.Constructions.Length == 1 ? analysis.Constructions[0] : null;
            if (analysis.ModelingDiagnostic != null || node?.Operation != "number" || node.Start != 0 || node.Length != source.Length)
            {
                error = analysis.ModelingDiagnostic ?? "В формуле доступны числа, ссылки, арифметика, math.pi, math.min и math.max.";
                return null;
            }
            if (node.Comments.Length != 0)
            {
                error = "Введите одно выражение Lua без комментариев.";
                return null;
            }

            var edits = new List<(int Start, int Length, string Text)>();
            foreach (var leaf in node.Numbers[0].Leaves.Where(leaf => leaf.ParameterReference >= 0 && !leaf.ToRadians))
            {
                var reference = analysis.ParameterReferences[leaf.ParameterReference];
                var option = _parameters?.FindOption(reference.Group.Name, reference.Parameter?.Name, rotationExpression);
                if (option != null)
                    edits.Add((leaf.Start - prefix.Length, leaf.Length, locals.GetOrDeclare(option)));
            }
            foreach (var name in node.Numbers[0].Leaves.Where(leaf => leaf.Unresolved != null))
            {
                if (_snapshot.Analysis.Constructions.Any(entry => entry.Start < offset && entry.Name == name.Unresolved))
                    continue;
                var matches = _parameters?.Options(rotationExpression).Where(option => option.Name == name.Unresolved).Take(2).ToArray();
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

        private string DisplayFormula(string source, LuaNumber number, bool rotationExpression)
        {
            if (number.Operation == "()" && number.Operands?.Length == 1)
                number = number.Operands[0];

            var edits = new List<(int Start, int Length, string Text)>();
            foreach (var leaf in number.Leaves)
            {
                var reference = LuaParameterLocals.FindReference(_snapshot.Analysis, leaf);
                var option = reference == null ? null : _parameters?.FindOption(reference.Group.Name, reference.Parameter?.Name, rotationExpression);
                if (option != null)
                    edits.Add((leaf.Start - number.Start, leaf.Length, ParameterFormula.DisplayPath(option, _parameters.Options(rotationExpression))));
            }
            return LuaTextEdits.Apply(source.Substring(number.Start, number.Length), edits);
        }

        internal Change PrepareArgumentLiteral(string source, Guid id, int field, double value, out string error)
        {
            error = "Проверьте числовое значение поля.";
            var entry = IsCurrent(source) ? _snapshot.EditableEntryFor(id) : null;
            if (!LuaPrimitiveSignatures.HasEditableArguments(entry?.Operation) || field < 0 || field >= entry.Numbers.Length)
                return null;
            var number = entry.Numbers[field];
            bool transform = LuaPrimitiveSignatures.IsTransform(entry.Operation);
            var values = transform ? _snapshot.Values.GetTransform(_snapshot.IndexOf(id)) : GetPrimitiveValues(id);
            if (number.Length == 0 || values == null)
                return null;

            values[field] = value;
            string text = LuaTextEdits.Apply(source, new[] {
                (number.Start, number.Length, LuaTextEdits.FormatNumber(value))
            });
            var analysis = _parser.Analyze(text);
            if (analysis.ModelingDiagnostic != null)
            {
                error = analysis.ModelingDiagnostic;
                return null;
            }
            var snapshot = CreateSnapshot(analysis);
            int index = Array.FindIndex(analysis.Constructions, item => item.Name == entry.Name && item.Operation == entry.Operation);
            var proposed = index >= 0 ? (transform ? snapshot.Values.GetTransform(index) : snapshot.Values.GetPrimitive(index)) : null;
            return proposed != null && proposed.SequenceEqual(values)
                ? new Change(text, snapshot, entry.Name, proposed) : null;
        }
    }
}
