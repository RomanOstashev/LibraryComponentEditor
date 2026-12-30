using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal enum PipeReassignment { Keep, Remove, Transfer }

    internal sealed partial class LuaConstructionDocument
    {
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
            error = analysis.ModelingDiagnostic;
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
                        error = "У выбранного порта уже есть трубопроводное подключение. Выберите порт без подключения. Существующее подключение сохранено.";
                        return null;
                    }
                    movesPipe = true;
                    edits.Add((pipes[0].PortNameOffset, pipes[0].PortNameLength, newName));
                }
            }

            string updated = LuaTextEdits.Apply(text, edits);
            var analysis = _parser.Analyze(updated);
            error = analysis.ModelingDiagnostic;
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
            error = analysis.ModelingDiagnostic;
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
            if (analysis.ModelingDiagnostic != null || analysis.PipeConnections.Any(entry => entry.Name == name)
                || HasOtherPortReference(analysis, name))
            {
                error = analysis.ModelingDiagnostic ?? "Не удалось проверить удаление трубопроводного подключения.";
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
    }
}
