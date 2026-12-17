using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        private readonly LuaDiagnostics _luaDiagnostics = new LuaDiagnostics();
        private readonly DispatcherTimer _syncTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        private LuaConstructionDocument _luaDocument;

        internal event Action<ConstructionModel, string> ConstructionsChanged;
        internal string LuaText => LuaSource.Text;
        internal bool HasUnsavedLua => LuaSource.HasChanges;
        internal StyleParameterValues ParameterValues => _luaDocument?.ParameterValues;
        internal IEnumerable<(Guid Id, SolidRecipe Shape)> ResultBodies =>
            _luaDocument?.ResultBodies ?? Enumerable.Empty<(Guid, SolidRecipe)>();

        internal SolidRecipe GetWorkingBody(Guid id) => _luaDocument?.GetWorkingBody(id);

        internal bool CanDerive(Guid id, string operation) =>
            !HasUnsavedLua && _luaDocument?.CanDerive(LuaText, id, operation) == true;

        private void RefreshParameterValues()
        {
            string json = ParametersSource.SavedText;
            if (_luaDocument == null || json == null || json == _modelParameters)
                return;

            _modelParameters = json;
            _luaDocument.SetParameterValues(StyleParameterValues.Read(json));
            if (_luaDocument.IsCurrent(LuaText))
                PublishLuaModel();
            else
                SynchronizeLua();
        }

        internal TemplateScriptEdit PrepareParameterReferenceEdit(string group, string parameter, string replacement)
        {
            if (_template == null)
                return null;
            LuaSource.Refresh();
            if (!LuaSource.IsEditing || LuaSource.HasChanges)
                throw new IOException("Перед изменением технического имени или удалением сохраните правки script.lua.");

            string source = LuaText;
            // Reuse the analysis only when it belongs to this exact source.
            SynchronizeLuaIfChanged(source);
            string updated = _luaDocument.PrepareParameterReferenceEdit(source, group, parameter, replacement);
            if (source != updated)
            {
                var diagnostic = _luaDiagnostics.Check(updated);
                if (diagnostic != null)
                    throw new IOException(diagnostic);
            }
            return new TemplateScriptEdit(_template.ScriptPath, source, updated);
        }

        private void ScheduleLuaSync()
        {
            _syncTimer.Stop();
            if (_luaDocument != null)
                _syncTimer.Start();
            ModelingAvailabilityChanged?.Invoke();
        }

        private void SynchronizeLua()
        {
            _syncTimer.Stop();
            if (_luaDocument == null)
                return;

            string source = LuaSource.Text;
            var analysis = LuaSource.IsEditing
                ? _luaDiagnostics.Analyze(source)
                : LuaAnalysis.FromError("Исходник Lua недоступен.");
            ShowLuaAnalysis(source, analysis);
        }

        private void SynchronizeLuaIfChanged(string source)
        {
            if (!_luaDocument.IsCurrent(source))
                SynchronizeLua();
        }

        private void ShowLuaAnalysis(string source, LuaAnalysis analysis)
        {
            _luaDocument.Refresh(source, analysis);
            PublishLuaModel();
        }

        private void PublishLuaModel()
        {
            _syncTimer.Stop();
            ConstructionsChanged?.Invoke(_luaDocument.Model, _luaDocument.Status);
        }

        internal (double[] Values, bool[] ReadOnly, bool[] Bindable, StyleParameterOption[] BoundParameters, string[] Formulas, string Operation, Guid? InputId) GetEditablePrimitive(Guid id)
        {
            if (_luaDocument == null || !LuaSource.IsEditing)
                return default;
            SynchronizeLuaIfChanged(LuaText);
            return _luaDocument.GetEditablePrimitive(LuaText, id);
        }

        internal bool HasResolvedPrimitive(Guid id) => _luaDocument?.GetEditablePrimitive(LuaText, id).Values != null;

        internal bool TryApplyPrimitive(string expectedText, string operation, Guid? id, double[] values, StyleParameterOption[] bindings,
            out Guid? resultId, out string error, string[] formulas = null, Guid? inputId = null, bool forcePlacement = false)
        {
            resultId = null;
            string source = LuaText;
            if (_luaDocument == null || !LuaSource.IsEditing || source != expectedText)
            {
                error = "Текст Lua изменился после открытия карточки. Черновик сохранён. Отмените построение и откройте карточку заново.";
                return false;
            }

            SynchronizeLuaIfChanged(source);
            if (!CheckParameterBindings(bindings, values, out error))
                return false;
            var change = _luaDocument.PreparePrimitive(source, operation, id, values, bindings, out error, formulas, inputId, forcePlacement);
            if (change == null)
                return false;

            var selection = new TemplateSelection(TemplateSelectionKind.Construction, change.Name);
            TemplateSelection? previous = id.HasValue ? selection : inputId.HasValue
                ? new TemplateSelection(TemplateSelectionKind.Construction, _luaDocument.Model.GetNode(inputId.Value).Name)
                : (TemplateSelection?)null;
            if (!TryCommitModelingChange(source, change, previous, selection, out error))
                return false;

            resultId = FindConstruction(change.Name);
            return true;
        }

        private bool CheckParameterBindings(StyleParameterOption[] bindings, double[] values, out string error)
        {
            error = null;
            if (!bindings.Any(binding => binding != null))
                return true;

            try
            {
                ParametersSource.Refresh();
                if (File.ReadAllText(_template.ParametersPath) != ParametersSource.SavedText)
                {
                    error = "parameters.json изменён на диске. Перечитайте файл и проверьте связи в черновике.";
                    return false;
                }
            }
            catch (Exception exception) when (FileErrors.IsExpected(exception))
            {
                error = "Не удалось проверить параметры стиля. " + exception.Message;
                return false;
            }

            RefreshParameterValues();
            for (int i = 0; i < bindings.Length; i++)
            {
                var binding = bindings[i];
                if (binding != null && (ParameterValues?.TryGetBinding(binding, out double current) != true
                    || current != values[i]))
                {
                    error = "Параметры стиля изменились. Проверьте значения в черновике.";
                    return false;
                }
            }
            return true;
        }

        internal bool CanRemoveConstruction(Guid id) =>
            LuaSource.IsEditing && _luaDocument?.CanRemove(LuaText, id) == true;

        internal string[] GetRemovalDependents(Guid id) =>
            CanRemoveConstruction(id) ? _luaDocument.Model.GetRemovalOrder(id)
                .Where(node => node.Id != id).Select(node => node.Name).ToArray() : Array.Empty<string>();

        internal bool TryRemoveConstruction(Guid id, out string error, bool cascade = false)
        {
            error = "Выберите распознанное построение в актуальном дереве.";
            if (!LuaSource.IsEditing || _luaDocument == null)
                return false;

            string source = LuaText;
            var change = cascade ? _luaDocument.PrepareCascadeRemoval(source, id, out error)
                : _luaDocument.PrepareRemoval(source, id, out error);
            if (change == null)
                return false;

            var selection = new TemplateSelection(TemplateSelectionKind.Construction, change.Name);
            return TryCommitModelingChange(source, change, selection, null, out error);
        }

        private bool TryCommitModelingChange(string source, LuaConstructionDocument.Change change,
            TemplateSelection? undoSelection, TemplateSelection? redoSelection, out string error)
        {
            if (!LuaSource.TrySaveText(change.Text, out error, resetTextUndo: true))
                return false;
            _history.Record(TemplateFile.Script, source, change.Text, undoSelection, redoSelection);
            _luaDocument.Accept(change);
            PublishLuaModel();
            return true;
        }

        internal Guid? FindConstruction(string name) => _luaDocument?.FindConstruction(name);

        internal bool TryEditLuaNumber(string expectedText, Guid nodeId, int argumentIndex, double value)
        {
            string source = LuaSource.Text;
            if (_luaDocument == null || !LuaSource.IsEditing || source != expectedText ||
                !_luaDocument.TryGetNumberEdit(source, nodeId, argumentIndex, value, out var range, out var replacement))
                return false;

            LuaSource.ReplaceText(range.Start, range.Length, replacement);
            SynchronizeLua();
            return true;
        }
    }
}
