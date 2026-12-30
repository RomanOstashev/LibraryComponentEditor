using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        internal IEnumerable<ConstructionArgument> GetPipeArguments(string name)
        {
            var pipe = _snapshot.Analysis.PipeConnections.FirstOrDefault(entry => entry.Name == name);
            if (pipe == null)
                yield break;

            foreach (var binding in new[] { (Label: "Тип соединения", Index: pipe.PipeConnectorReference),
                         (Label: "Типоразмер резьбы", Index: pipe.PipeThreadReference) })
            {
                if (binding.Index >= 0)
                {
                    var reference = _snapshot.Analysis.ParameterReferences[binding.Index];
                    yield return new ConstructionArgument(binding.Label, null,
                        reference.Group.Name + "." + reference.Parameter.Name, false);
                }
            }

            var paths = new HashSet<string>();
            foreach (var leaf in pipe.Numbers.SelectMany(number => number.Leaves))
            {
                var reference = LuaParameterLocals.FindReference(_snapshot.Analysis, leaf, includeConverted: true);
                if (reference == null)
                    continue;
                string path = reference.Group.Name + "." + reference.Parameter.Name;
                if (paths.Add(path))
                    yield return new ConstructionArgument("Номинальный диаметр DN", null, path, false);
            }
        }

        private static bool ValidPipeEnum(string type, string name) =>
            global::LibraryComponentEditor.ParameterValues.CoreEnums[type].Contains(name, StringComparer.Ordinal);

        internal IReadOnlyList<StyleParameterOption> PipeDiameterParameters =>
            _parameters?.Options(allowAllNumeric: false) ?? Array.Empty<StyleParameterOption>();

        internal (string Value, string Label)[] PipeEnumOptions(string type) =>
            _parameters?.CoreEnumOptions(type).Select(option =>
                ("=" + PipeParameterExpression(option.Group, option.Name), "Параметр: " + option.Label)).ToArray()
            ?? Array.Empty<(string Value, string Label)>();

        private static string PipeParameterExpression(string group, string parameter) =>
            $"Style.GetParameterValues()[{LuaTextEdits.Quote(group)}][{LuaTextEdits.Quote(parameter)}]";

        private string ReadPipeParameter(int index)
        {
            if (index < 0)
                return null;
            var reference = _snapshot.Analysis.ParameterReferences[index];
            return "=" + PipeParameterExpression(reference.Group.Name, reference.Parameter.Name);
        }

        private bool IsValidPipeParameter(string type, string selection) =>
            selection != null && PipeEnumOptions(type).Any(option => option.Value == selection);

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
                || !(entry.PipeConnectorReference >= 0
                    ? IsValidPipeParameter("PipeConnectorType", ReadPipeParameter(entry.PipeConnectorReference))
                    : ValidPipeEnum("PipeConnectorType", entry.Operation))
                || (entry.Operation == "Thread" || entry.PipeConnectorReference >= 0)
                    && !(entry.PipeThreadReference >= 0
                        ? IsValidPipeParameter("PipeThreadSize", ReadPipeParameter(entry.PipeThreadReference))
                        : ValidPipeEnum("PipeThreadSize", entry.PipeThreadSize))))
            {
                error = "Чтобы изменить это подключение, отредактируйте script.lua вручную.";
                return false;
            }
            current = entries.SingleOrDefault();
            return true;
        }

        internal (string Type, string Diameter, string Thread) ReadPipeConnection(string source, string port, out string error)
        {
            if (!TryFindPipeConnection(source, port, out var current, out error) || current == null)
                return default;
            string diameter = current.Numbers.Length == 0 ? null : DisplayFormula(source, current.Numbers[0], false);
            if (diameter != null && !NumberInput.TryReadReal(diameter, out _))
                diameter = "=" + diameter;
            return (ReadPipeParameter(current.PipeConnectorReference) ?? current.Operation, diameter,
                ReadPipeParameter(current.PipeThreadReference) ?? current.PipeThreadSize);
        }

        internal Change PreparePipeConnection(string source, string port, string connector, string diameter, out string error) =>
            PreparePipeConnection(source, port, connector, connector == "Thread" ? null : diameter,
                connector == "Thread" ? diameter : null, out error);

        internal Change PreparePipeConnection(string source, string port, string connector, string diameter, string thread, out string error)
        {
            if (!TryFindPipeConnection(source, port, out var current, out error))
                return null;
            bool boundConnector = IsValidPipeParameter("PipeConnectorType", connector);
            if (!boundConnector && !ValidPipeEnum("PipeConnectorType", connector))
            {
                error = "Выберите тип трубопроводного соединения.";
                return null;
            }
            string connectorExpression = boundConnector ? connector.Substring(1) : "PipeConnectorType." + connector;
            string threadExpression = null;
            if (connector == "Thread" || boundConnector)
            {
                if (IsValidPipeParameter("PipeThreadSize", thread))
                    threadExpression = thread.Substring(1);
                else if (ValidPipeEnum("PipeThreadSize", thread))
                    threadExpression = "PipeThreadSize." + thread;
                else
                {
                    error = "Выберите типоразмер резьбы или параметр PipeThreadSize.";
                    return null;
                }
            }

            string number = null;
            int offset = current?.Start ?? source.Length;
            var locals = new LuaParameterLocals(_snapshot.Analysis, offset, scopeOffset: 0);
            if (connector != "Thread")
            {
                if (NumberInput.TryReadReal(diameter, out double numeric) && numeric > 0)
                    number = LuaTextEdits.FormatNumber(numeric);
                else
                {
                    string expression = (diameter ?? "").Trim().TrimStart('=');
                    number = PrepareFormula(ParameterFormula.ToLua(expression, PipeDiameterParameters), locals, offset, ref error, rotationExpression: false);
                    if (number == null)
                        return null;
                }
            }

            string argument = boundConnector
                ? $"({connectorExpression} == PipeConnectorType.Thread and {threadExpression} or {number})"
                : threadExpression ?? number;
            string call = $"Style.GetPort({LuaTextEdits.Quote(port)}):SetPipeParameters({connectorExpression}, {argument})";
            string updated = current == null ? LuaTextEdits.InsertLines(source, offset, new[] { call })
                : LuaTextEdits.Apply(source, new[] { (current.Start, current.Length, call) });
            updated = locals.InsertDeclarations(updated);
            var analysis = _parser.Analyze(updated);
            var entries = analysis.PipeConnections.Where(entry => entry.Name == port).Take(2).ToArray();
            if (analysis.ModelingDiagnostic != null || entries.Length != 1 || HasOtherPortReference(analysis, port))
            {
                error = analysis.ModelingDiagnostic ?? "LCE не распознал результирующее подключение. Проверьте выражения в script.lua.";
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
