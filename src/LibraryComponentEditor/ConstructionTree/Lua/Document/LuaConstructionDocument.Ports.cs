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
            var snapshot = AnalyzePortPlacementEdit(updated, name,
                "LCE не смог распознать сохранённое размещение. Проверьте выражения и порядок объявления.",
                out _, out error);
            return snapshot == null ? null : new Change(updated, snapshot, name);
        }

        // All port placement edits must round-trip through the same parser and evaluated placement rules.
        private LuaConstructionSnapshot AnalyzePortPlacementEdit(string text, string name, string invalidPlacement,
            out double[] values, out string error)
        {
            values = null;
            var analysis = _parser.Analyze(text);
            var actual = analysis.PortPlacements.Where(port => port.Name == name).Take(2).ToArray();
            if (analysis.ModelingDiagnostic != null || actual.Length != 1 || HasOtherPortReference(analysis, name))
            {
                error = analysis.ModelingDiagnostic ?? invalidPlacement;
                return null;
            }
            var snapshot = CreateSnapshot(analysis);
            values = snapshot.Values.GetPortPlacement(actual[0], out error);
            return values == null ? null : snapshot;
        }
    }
}
