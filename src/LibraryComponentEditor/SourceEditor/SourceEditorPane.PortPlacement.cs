using System;
using System.IO;
using System.Collections.Generic;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using System.Linq;
using System.Xml.Linq;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        internal string[] GetPortFields(string name, out string error)
        {
            if (!TryReadPortSources(name, out error))
                return null;
            return _luaDocument.GetPortFields(LuaText, name, out error);
        }

        internal IEnumerable<ConstructionRow> GetPortRows() =>
            PlacedPortNames.Select(name => ConstructionRow.CreatePort(name, _luaDocument.Model, _luaDocument.GetPortArguments(name),
                _luaDocument.GetPipeArguments(name)));

        internal string[] PlacedPortNames => _luaDocument?.PlacedPortNames ?? Array.Empty<string>();

        internal double[] GetPortPreview(string name) =>
            _luaDocument == null || string.IsNullOrEmpty(name) ? null : _luaDocument.GetPortPreview(name);

        internal string SavePortPlacement(string name, string expectedScript, string[] fields)
        {
            if (!TryReadPortSources(name, out string error))
                return error;
            if (LuaText != expectedScript)
                return "Исходник Lua изменился. Откройте размещение порта заново.";
            var change = _luaDocument.PreparePortPlacement(LuaText, name, fields, out error);
            if (change != null)
                change = _luaDocument.DetachPortFace(change, out error);
            return CommitPortValues(name, change, error);
        }

        internal bool CanReversePortAxis(string name) =>
            name != null && !HasUnsavedLua && !ParametersSource.HasChanges && !TrialActive
            && _luaDocument?.CanReversePortAxis(LuaText, name) == true && HasUniquePortDefinition(name);

        internal string ReversePortAxis(string name, string expectedScript, out bool sourcesChanged)
        {
            sourcesChanged = false;
            if (TrialActive)
                return "Завершите проверку типоразмера перед разворотом порта.";

            // Refresh can load external edits. Never apply the action to a different placement
            // from the one selected by the user, including parameter defaults used in its formulas.
            string expectedParameters = ParametersSource.SavedText;
            bool available = TryReadPortSources(name, out string error);
            sourcesChanged = LuaText != expectedScript || ParametersSource.SavedText != expectedParameters;
            if (sourcesChanged)
                return "Исходники порта изменились. Проверьте обновлённое размещение и повторите разворот.";
            if (!available)
                return error;

            var change = _luaDocument.PreparePortAxisReversal(LuaText, name, out error);
            return CommitPortValues(name, change, error);
        }

        private bool HasUniquePortDefinition(string name)
        {
            if (!ParametersSource.IsEditing || ParametersSource.SavedText == null)
                return false;
            try { return ReadPortDefinition(name, out _) != null; }
            catch (Exception exception) when (FileErrors.IsExpected(exception)) { return false; }
        }

        private string CommitPortValues(string name, LuaConstructionDocument.Change change, string error)
        {
            if (change == null)
                return error;
            if (change.Text == LuaText)
                return null;
            var selection = new TemplateSelection(TemplateSelectionKind.Port, name);
            return TryCommitModelingChange(LuaText, change, selection, selection, out error) ? null : error;
        }

        internal bool CanRemovePortPlacement(string name) =>
            name != null && !HasUnsavedLua && !ParametersSource.HasChanges
            && _luaDocument?.CanRemovePortPlacement(LuaText, name) == true;

        internal bool TryRemovePortPlacement(string name, out string error)
        {
            if (!TryReadPortSources(name, out error))
                return false;
            var change = _luaDocument.PreparePortRemoval(LuaText, name, out error);
            return change != null && TryCommitModelingChange(LuaText, change,
                new TemplateSelection(TemplateSelectionKind.Port, name), null, out error);
        }

        internal string ReassignPortPlacement(string name, string replacement, string expectedScript)
        {
            if (!TryReadPortSources(name, out var ports, out var original, out string error))
                return error;
            var target = FindUniquePort(ports, replacement);
            if (target == null)
                return MissingPortDefinition;
            if (LuaText != expectedScript)
                return "Исходник Lua изменился. Откройте размещение порта заново.";
            var pipeReassignment = !PortsView.HasPipeCategory(original) ? PipeReassignment.Keep
                : PortsView.HasPipeCategory(target) ? PipeReassignment.Transfer : PipeReassignment.Remove;
            var change = _luaDocument.ReassignPortPlacement(LuaText, name, replacement, out error, pipeReassignment);
            if (change == null)
                return error;
            return TryCommitModelingChange(LuaText, change, new TemplateSelection(TemplateSelectionKind.Port, name),
                new TemplateSelection(TemplateSelectionKind.Port, replacement), out error) ? null : error;
        }

        internal TemplateScriptEdit PreparePortScriptEdit(string name, string replacement, bool removePipe)
        {
            if (!TryReadPortSources(name, out string error))
                throw new IOException(error);
            string source = LuaText;
            string updated = _luaDocument.EditPortDeclaration(source, name, replacement, removePipe, out error);
            if (updated == null)
                throw new IOException(error);
            return new TemplateScriptEdit(_template.ScriptPath, source, updated);
        }

        internal TemplateScriptEdit PreparePortRemovalGuard(string name)
        {
            if (!TryReadPortSources(name, out string error))
                throw new IOException(error);
            if (_luaDocument.HasPortReference(LuaText, name))
                throw new IOException("Сначала удалите или измените обращение к порту в script.lua. Название для отображения можно менять без правки Lua.");
            return new TemplateScriptEdit(_template.ScriptPath, LuaText, LuaText);
        }

        private const string MissingPortDefinition = "В parameters.json нужен один существующий порт с этим техническим именем.";

        private static XElement FindUniquePort(XElement ports, string name)
        {
            var entries = ports?.Elements("item").Where(port => (string)port.Element("name") == name).Take(2).ToArray();
            return entries?.Length == 1 ? entries[0] : null;
        }

        private XElement ReadPortDefinition(string name, out XElement ports)
        {
            ports = ParametersDocument.ReadSource(ParametersSource.SavedText).Element("ports");
            return FindUniquePort(ports, name);
        }

        private bool TryReadPortSources(string name, out string error) =>
            TryReadPortSources(name, out _, out _, out error);

        private bool TryReadPortSources(string name, out XElement ports, out XElement port, out string error)
        {
            ports = null;
            port = null;
            error = "Сначала сохраните или отмените правки Lua и JSON.";
            if (_luaDocument == null || !LuaSource.Refresh() || !LuaSource.IsEditing || HasUnsavedLua
                || !ParametersSource.Refresh() || !ParametersSource.IsEditing || ParametersSource.HasChanges)
                return false;
            try
            {
                port = ReadPortDefinition(name, out ports);
                if (port == null)
                {
                    error = MissingPortDefinition;
                    return false;
                }
                RefreshParameterValues();
                SynchronizeLuaIfChanged(LuaText);
                error = null;
                return true;
            }
            catch (Exception exception) when (FileErrors.IsExpected(exception))
            {
                error = "Не удалось проверить исходники порта. " + exception.Message;
                return false;
            }
        }
    }
}
