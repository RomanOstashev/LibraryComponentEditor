using System;
using System.IO;
using System.Collections.Generic;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using System.Linq;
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
            if (!TryReadPortSources(name, out string error) || !TryReadPortSources(replacement, out error))
                return error;
            if (LuaText != expectedScript)
                return "Исходник Lua изменился. Откройте размещение порта заново.";
            var pipeReassignment = !HasSavedPipeCategory(name) ? PipeReassignment.Keep
                : HasSavedPipeCategory(replacement) ? PipeReassignment.Transfer : PipeReassignment.Remove;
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

        internal void RequirePortWithoutLuaReferences(string name)
        {
            if (!TryReadPortSources(name, out string error))
                throw new IOException(error);
            if (_luaDocument.HasPortReference(LuaText, name))
                throw new IOException("Сначала удалите или измените обращение к порту в script.lua. Название для отображения можно менять без правки Lua.");
        }

        private bool TryReadPortSources(string name, out string error)
        {
            error = "Сначала сохраните или отмените правки Lua и JSON.";
            if (_luaDocument == null || !LuaSource.Refresh() || !LuaSource.IsEditing || HasUnsavedLua
                || !ParametersSource.Refresh() || !ParametersSource.IsEditing || ParametersSource.HasChanges)
                return false;
            try
            {
                var json = ParametersDocument.ReadSource(ParametersSource.SavedText);
                if (json.Element("ports")?.Elements("item").Count(port => (string)port.Element("name") == name) != 1)
                {
                    error = "В parameters.json нужен один существующий порт с этим техническим именем.";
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
