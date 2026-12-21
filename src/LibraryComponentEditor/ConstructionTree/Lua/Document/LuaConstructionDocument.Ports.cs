using System;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        private const string UnsupportedPort = "В Lua есть другое обращение к порту. LCE не может безопасно заменить размещение; проверьте исходник.";
        private LuaConstruction[] PortPlacements => _snapshot.Analysis.PortPlacements;

        internal string[] PlacedPortNames => PortPlacements.Select(port => port.Name).Distinct(StringComparer.Ordinal).ToArray();

        internal bool HasPortReference(string text, string name) =>
            !IsCurrent(text) || PortPlacements.Any(p => p.Name == name)
            || HasOtherPortReference(_snapshot.Analysis, name);

        private static bool HasOtherPortReference(LuaAnalysis analysis, string name) =>
            analysis.OtherPortReferences.Any(reference => reference == null || reference == name);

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
            var expressions = fields.Select(field =>
            {
                string value = field.Trim();
                if (NumberInput.TryReadReal(value, out double numeric))
                    return LuaTextEdits.FormatNumber(numeric);
                return "(" + ParameterFormula.ToLua(value.StartsWith("=") ? value.Substring(1) : value, options) + ")";
            }).ToArray();

            // Validate each field as exactly one supported expression before inserting source.
            foreach (string expression in expressions.Where(e => e.StartsWith("(")).Distinct(StringComparer.Ordinal))
            {
                string probe = "local lce_value = " + expression;
                var parsed = _parser.Analyze(probe);
                var number = parsed.Constructions.Length == 1 ? parsed.Constructions[0] : null;
                if (number?.Operation != "number" || number.Start != 0 || number.Length != probe.Length
                    || number.Comments.Length != 0)
                {
                    error = "Введите число или поддерживаемую формулу Lua без комментариев.";
                    return null;
                }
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
