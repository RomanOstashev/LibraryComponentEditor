using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        private const string UnsupportedPort = "В Lua есть другое обращение к порту. LCE не может безопасно заменить размещение; проверьте исходник.";
        private LuaConstruction[] PortPlacements => _snapshot.Analysis.PortPlacements;

        internal string[] PlacedPortNames => PortPlacements.Select(port => port.Name).Distinct(StringComparer.Ordinal).ToArray();

        internal IEnumerable<ConstructionArgument> GetPortArguments(string name)
        {
            var port = PortPlacements.FirstOrDefault(entry => entry.Name == name);
            if (port == null)
                yield break;
            for (int i = 0; i < port.Numbers.Length; i++)
            {
                var seen = new HashSet<(Guid?, string)>();
                foreach (var leaf in port.Numbers[i].Leaves)
                {
                    var reference = LuaParameterLocals.FindReference(_snapshot.Analysis, leaf, includeConverted: true);
                    if (reference == null)
                        continue;
                    Guid? input = leaf.Dependency < 0 ? (Guid?)null : _snapshot.Model.Nodes[leaf.Dependency].Id;
                    string path = reference.Group.Name + "." + reference.Parameter.Name;
                    if (seen.Add((input, path)))
                        yield return new ConstructionArgument(PortPlacementFields.ArgumentName(i), input, path, i >= 3);
                }
            }
        }

        internal string[] GetPortFields(string text, string name, out string error)
        {
            error = null;
            if (!TryFindPortPlacement(text, name, out var port, out error))
                return null;
            return port == null ? new[] { "0", "0", "0", "0", "0", "1", "1", "0", "0" }
                : port.Numbers.Select(n => DisplayFormula(text, n, true)).ToArray();
        }

        private bool TryFindPortPlacement(string text, string name, out LuaConstruction port, out string error)
        {
            port = null;
            error = "Исправьте ошибки Lua и откройте карточку порта заново.";
            if (!IsCurrent(text))
                return false;
            var matches = PortPlacements.Where(p => p.Name == name).Take(2).ToArray();
            if (matches.Length > 1 || HasOtherPortReference(_snapshot.Analysis, name))
            {
                error = UnsupportedPort;
                return false;
            }
            port = matches.SingleOrDefault();
            if (port != null && port.Numbers.Any(n => n.Length == 0))
            {
                error = "В выражении размещения есть комментарии. Отредактируйте его в Lua.";
                return false;
            }
            error = null;
            return true;
        }

        internal double[] GetPortPreview(string name) =>
            PortPlacements.Count(p => p.Name == name) == 1 && !HasOtherPortReference(_snapshot.Analysis, name)
                ? (_trialValues ?? _snapshot.Values).GetPortPlacement(PortPlacements.First(p => p.Name == name), out _)
                : null;

        internal bool CanReversePortAxis(string text, string name) =>
            TryFindPortPlacement(text, name, out var port, out _) && port != null
            && _snapshot.Values.GetPortPlacement(port, out _) != null;

        internal Change PreparePortAxisReversal(string text, string name, out string error)
        {
            if (!TryFindPortPlacement(text, name, out var port, out error))
                return null;
            if (port == null)
            {
                error = "Сначала разместите порт.";
                return null;
            }
            var before = _snapshot.Values.GetPortPlacement(port, out error);
            if (before == null)
                return null;

            // X remains fixed. Reversing Z also reverses the derived Y = Z × X,
            // preserving the right-handed basis without changing the origin or other Lua calls.
            string updated = LuaTextEdits.Apply(text, port.Numbers.Skip(3).Take(3)
                .Select(number => (number.Start, number.Length, NegatePortAxisExpression(text, number))));
            var analysis = _parser.Analyze(updated);
            var actual = analysis.PortPlacements.Where(entry => entry.Name == name).Take(2).ToArray();
            if (analysis.Diagnostic != null || actual.Length != 1 || HasOtherPortReference(analysis, name))
            {
                error = analysis.Diagnostic ?? "Не удалось проверить разворот порта.";
                return null;
            }
            var snapshot = CreateSnapshot(analysis);
            var after = snapshot.Values.GetPortPlacement(actual[0], out error);
            if (after == null)
                return null;
            if (before.Where((value, i) => after[i] != (i >= 3 && i < 6 ? -value : value)).Any())
            {
                error = "Разворот изменил остальные параметры размещения.";
                return null;
            }
            return new Change(updated, snapshot, name);
        }

        private static string NegatePortAxisExpression(string source, LuaNumber number)
        {
            string original = source.Substring(number.Start, number.Length);
            if (number.CanEditLiteral)
                return number.Value == 0 ? original : original.StartsWith("-", StringComparison.Ordinal)
                    ? original.Substring(1).TrimStart() : "-" + original;

            // Unwrap a prior negation only when the parser confirms its complete operand.
            // Retain parameter references and formula precedence instead of baking evaluated values into Lua.
            if (number.Operation == "neg" && number.Operands?.Length == 1
                && number.Operands[0].Operation == "()" && number.Operands[0].Operands?.Length == 1)
            {
                var inner = number.Operands[0].Operands[0];
                if (inner.Length > 0 && original == "-(" + source.Substring(inner.Start, inner.Length) + ")")
                    return source.Substring(inner.Start, inner.Length);
            }
            return "-(" + original + ")";
        }

        internal Change PreparePortPlacement(string text, string name, string[] fields, out string error)
        {
            if (!TryFindPortPlacement(text, name, out var port, out error))
                return null;
            if (fields.Length != 9 || fields.Any(string.IsNullOrWhiteSpace))
            {
                error = "Заполните координаты и направления осей.";
                return null;
            }

            var options = TrialOptions.ToArray();
            int offset = port?.Start ?? text.Length;
            var locals = new LuaParameterLocals(_snapshot.Analysis, offset, scopeOffset: 0);
            var expressions = new string[fields.Length];
            for (int i = 0; i < fields.Length; i++)
            {
                string value = fields[i].Trim();
                if (NumberInput.TryReadReal(value, out double numeric))
                {
                    expressions[i] = LuaTextEdits.FormatNumber(numeric);
                    continue;
                }

                string display = value.StartsWith("=", StringComparison.Ordinal) ? value.Substring(1).Trim() : value;
                var binding = options.FirstOrDefault(option => display == ParameterFormula.DisplayPath(option, options));
                expressions[i] = binding != null ? locals.GetOrDeclare(binding)
                    : PrepareFormula(ParameterFormula.ToLua(display, options), locals, offset, ref error, rotationExpression: true);
                if (expressions[i] == null)
                    return null;
            }

            string updated;
            if (port != null)
                updated = LuaTextEdits.Apply(text, port.Numbers.Select((n, i) => (n.Start, n.Length, expressions[i])));
            else
            {
                string Triple(string constructor, int start) =>
                    constructor + "(" + string.Join(", ", expressions.Skip(start).Take(3)) + ")";
                string statement = $"Style.GetPort({LuaTextEdits.Quote(name)}):SetPlacement(Placement3D("
                    + $"{Triple("Point3D", 0)}, {Triple("Vector3D", 3)}, {Triple("Vector3D", 6)}))";
                updated = LuaTextEdits.InsertLines(text, text.Length, new[] { statement });
            }

            updated = locals.InsertDeclarations(updated);
            var analysis = _parser.Analyze(updated);
            var actual = analysis.PortPlacements.Where(p => p.Name == name).Take(2).ToArray();
            if (analysis.Diagnostic != null || actual.Length != 1 || HasOtherPortReference(analysis, name))
            {
                error = analysis.Diagnostic ?? "LCE не смог распознать сохранённое размещение. Проверьте выражения и порядок объявления.";
                return null;
            }
            var snapshot = CreateSnapshot(analysis);
            if (snapshot.Values.GetPortPlacement(actual[0], out error) == null)
                return null;
            return new Change(updated, snapshot, name);
        }
    }
}
