using System;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        private static bool ValidPipeEnum(string type, string name) =>
            LibraryComponentEditor.ParametersJson.ParameterValues.CoreEnums[type].Contains(name, StringComparer.Ordinal);

        private bool TryFindPipeConnection(string source, string port, out LuaConstruction current, out string error)
        {
            current = null;
            error = null;
            if (!IsCurrent(source) || HasOtherPortReference(_snapshot.Analysis, port))
            {
                error = "Не удалось безопасно прочитать обращение к порту в Lua.";
                return false;
            }

            var entries = _snapshot.Analysis.PipeConnections.Where(entry => entry.Name == port).Take(2).ToArray();
            if (entries.Length > 1 || entries.Any(entry => entry.Comments.Length != 0
                || !ValidPipeEnum("PipeConnectorType", entry.Operation)
                || entry.Operation == "Thread" && !ValidPipeEnum("PipeThreadSize", entry.PipeThreadSize)))
            {
                error = "Редактирование этого подключения требует ручной правки Lua.";
                return false;
            }
            current = entries.SingleOrDefault();
            return true;
        }

        internal (string Type, string Diameter) ReadPipeConnection(string source, string port, out string error)
        {
            if (!TryFindPipeConnection(source, port, out var current, out error) || current == null)
                return default;
            return (current.Operation, current.PipeThreadSize ?? DisplayFormula(source, current.Numbers[0], false));
        }

        internal Change PreparePipeConnection(string source, string port, string connector, string diameter, out string error)
        {
            if (!TryFindPipeConnection(source, port, out var current, out error))
                return null;
            if (!ValidPipeEnum("PipeConnectorType", connector))
            {
                error = "Выберите тип трубопроводного соединения.";
                return null;
            }
            string argument;
            int offset = current?.Start ?? source.Length;
            var locals = new LuaParameterLocals(_snapshot.Analysis, offset, scopeOffset: 0);
            if (connector == "Thread")
            {
                if (!ValidPipeEnum("PipeThreadSize", diameter))
                {
                    error = "Выберите типоразмер резьбы.";
                    return null;
                }
                argument = "PipeThreadSize." + diameter;
            }
            else if (NumberInput.TryReadReal(diameter, out double numeric) && numeric > 0)
                argument = LuaTextEdits.FormatNumber(numeric);
            else
            {
                var options = TrialOptions.Where(option => option.Type != "Angle").ToArray();
                string expression = (diameter ?? "").Trim().TrimStart('=');
                argument = PrepareFormula(ParameterFormula.ToLua(expression, options), locals, offset, ref error, rotationExpression: false);
                if (argument == null)
                    return null;
            }

            string call = $"Style.GetPort({LuaTextEdits.Quote(port)}):SetPipeParameters(PipeConnectorType.{connector}, {argument})";
            string updated = current == null ? LuaTextEdits.InsertLines(source, offset, new[] { call })
                : LuaTextEdits.Apply(source, new[] { (current.Start, current.Length, call) });
            updated = locals.InsertDeclarations(updated);
            var analysis = _parser.Analyze(updated);
            var entries = analysis.PipeConnections.Where(entry => entry.Name == port).Take(2).ToArray();
            if (analysis.Diagnostic != null || entries.Length != 1 || HasOtherPortReference(analysis, port))
            {
                error = analysis.Diagnostic ?? "LCE не смог распознать сохранённое подключение.";
                return null;
            }
            var snapshot = CreateSnapshot(analysis);
            if (connector != "Thread" && !snapshot.Values.HasValidPipeDiameter(entries[0].Numbers[0]))
            {
                error = "Номинальный диаметр должен быть положительным числом или длиной.";
                return null;
            }
            return new Change(updated, snapshot, port);
        }
    }
}
