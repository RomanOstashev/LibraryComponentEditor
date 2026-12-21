using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal enum PipeReassignment { Keep, Remove, Transfer }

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

        internal bool CanRemovePortPlacement(string text, string name) =>
            TryFindPortPlacement(text, name, out var port, out _) && port != null && port.Comments.Length == 0
            && IsRemovablePipe(PipeConnectionsForPort(name));

        internal Change PreparePortRemoval(string text, string name, out string error)
        {
            var working = WithoutPipeConnection(text, name, out error);
            if (working == null)
                return null;
            return working.RemovePortPlacement(working._parsedText, name, out error);
        }

        private Change RemovePortPlacement(string text, string name, out string error)
        {
            if (!TryFindPortPlacement(text, name, out var port, out error))
                return null;
            if (port == null || port.Comments.Length != 0)
            {
                error = "Не удалось безопасно удалить размещение порта. Проверьте Lua.";
                return null;
            }

            int start = ReadFaceLink(text, port.Start)?.Start ?? port.Start;
            string updated = LuaTextEdits.RemoveStandaloneStatement(text, start, port.Start + port.Length - start);
            var analysis = _parser.Analyze(updated);
            error = analysis.Diagnostic;
            if (error == null && (analysis.PortPlacements.Any(entry => entry.Name == name)
                || analysis.PipeConnections.Any(entry => entry.Name == name) || HasOtherPortReference(analysis, name)))
                error = "Не удалось проверить удаление построения порта.";
            return error == null ? new Change(updated, CreateSnapshot(analysis), name) : null;
        }

        internal Change ReassignPortPlacement(string text, string name, string replacement, out string error,
            PipeReassignment pipeReassignment = PipeReassignment.Keep)
        {
            if (pipeReassignment == PipeReassignment.Remove)
            {
                var working = WithoutPipeConnection(text, name, out error);
                return working?.ReassignPortPlacement(working._parsedText, name, replacement, out error);
            }
            if (!TryFindPortPlacement(text, name, out var port, out error)
                || !TryFindPortPlacement(text, replacement, out var target, out error))
                return null;
            if (port == null || port.PortNameLength <= 0 || target != null)
            {
                error = target != null ? "У выбранного порта уже есть размещение."
                    : "Сначала разместите исходный порт в 3D.";
                return null;
            }
            string newName = LuaTextEdits.Quote(replacement);
            var edits = new List<(int Start, int Length, string Text)> { (port.PortNameOffset, port.PortNameLength, newName) };
            bool movesPipe = false;
            if (pipeReassignment == PipeReassignment.Transfer)
            {
                var pipes = PipeConnectionsForPort(name);
                if (pipes.Length > 1 || pipes.Any(entry => entry.PortNameLength <= 0))
                {
                    error = "Не удалось безопасно перенести трубопроводное подключение. Проверьте Lua.";
                    return null;
                }
                if (pipes.Length == 1)
                {
                    if (PipeConnectionsForPort(replacement).Length != 0)
                    {
                        error = "У выбранного порта уже есть трубопроводное подключение. Оно не было перезаписано.";
                        return null;
                    }
                    movesPipe = true;
                    edits.Add((pipes[0].PortNameOffset, pipes[0].PortNameLength, newName));
                }
            }

            string updated = LuaTextEdits.Apply(text, edits);
            var analysis = _parser.Analyze(updated);
            error = analysis.Diagnostic;
            if (error == null && (analysis.PortPlacements.Count(entry => entry.Name == replacement) != 1
                || analysis.PortPlacements.Any(entry => entry.Name == name)
                || movesPipe && (analysis.PipeConnections.Count(entry => entry.Name == replacement) != 1
                    || analysis.PipeConnections.Any(entry => entry.Name == name)
                    || HasOtherPortReference(analysis, replacement))))
                error = "Не удалось проверить переназначение в Lua.";
            return error == null ? new Change(updated, CreateSnapshot(analysis), replacement) : null;
        }

        internal string RenamePortPlacement(string text, string name, string replacement, out string error) =>
            EditPortDeclaration(text, name, replacement, false, out error);

        internal string EditPortDeclaration(string text, string name, string replacement, bool removePipe, out string error)
        {
            if (removePipe)
            {
                var working = WithoutPipeConnection(text, name, out error);
                return working?.EditPortDeclaration(working._parsedText, name, replacement, false, out error);
            }
            if (name == replacement)
            {
                error = null;
                return text;
            }
            if (!TryFindPortPlacement(text, name, out var port, out error))
                return null;
            if (HasPortReference(text, replacement))
            {
                error = "Новое техническое имя уже используется в Lua.";
                return null;
            }
            var references = (port == null ? Enumerable.Empty<LuaConstruction>() : new[] { port })
                .Concat(_snapshot.Analysis.PipeConnections.Where(entry => entry.Name == name)).ToArray();
            if (references.Length == 0)
                return text;
            if (references.Any(entry => entry.PortNameLength <= 0))
            {
                error = "Не удалось найти техническое имя порта в Lua.";
                return null;
            }
            string updated = LuaTextEdits.Apply(text, references.Select(entry =>
                (entry.PortNameOffset, entry.PortNameLength, LuaTextEdits.Quote(replacement))));
            var analysis = _parser.Analyze(updated);
            error = analysis.Diagnostic;
            var actual = analysis.PortPlacements.Concat(analysis.PipeConnections);
            if (error == null && (actual.Count(entry => entry.Name == replacement) != references.Length
                || actual.Any(entry => entry.Name == name)))
                error = "Не удалось проверить переименование в Lua.";
            return error == null ? updated : null;
        }

        private LuaConstruction[] PipeConnectionsForPort(string name) =>
            _snapshot.Analysis.PipeConnections.Where(entry => entry.Name == name).Take(2).ToArray();

        private static bool IsRemovablePipe(LuaConstruction[] pipes) =>
            pipes.Length == 0 || pipes.Length == 1 && pipes[0].Comments.Length == 0;

        private LuaConstructionDocument WithoutPipeConnection(string text, string name, out string error)
        {
            if (!TryFindPortPlacement(text, name, out _, out error))
                return null;
            var pipes = PipeConnectionsForPort(name);
            if (pipes.Length == 0)
                return this;
            if (!IsRemovablePipe(pipes))
            {
                error = "Не удалось безопасно удалить трубопроводное подключение. Проверьте Lua.";
                return null;
            }

            string updated = LuaTextEdits.RemoveStandaloneStatement(text, pipes[0].Start, pipes[0].Length);
            var analysis = _parser.Analyze(updated);
            if (analysis.Diagnostic != null || analysis.PipeConnections.Any(entry => entry.Name == name)
                || HasOtherPortReference(analysis, name))
            {
                error = analysis.Diagnostic ?? "Не удалось проверить удаление трубопроводного подключения.";
                return null;
            }
            var working = new LuaConstructionDocument(_parser) { _parameters = _parameters };
            working.Accept(updated, CreateSnapshot(analysis));
            return working;
        }

        internal bool HasPortReference(string text, string name) =>
            !IsCurrent(text) || PortPlacements.Any(p => p.Name == name)
            || _snapshot.Analysis.PipeConnections.Any(entry => entry.Name == name)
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
