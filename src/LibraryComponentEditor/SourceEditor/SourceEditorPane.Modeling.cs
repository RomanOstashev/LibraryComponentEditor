using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        private readonly LuaDiagnostics _luaDiagnostics = new LuaDiagnostics();
        private readonly DispatcherTimer _syncTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        private LuaConstructionSync _luaSync;

        internal event Action<ConstructionModel, string> ConstructionsChanged;
        internal string LuaText => LuaSource.Text;
        internal IEnumerable<KeyValuePair<Guid, double[]>> ResultBlocks =>
            _luaSync?.ResultBlocks ?? Enumerable.Empty<KeyValuePair<Guid, double[]>>();

        private void ScheduleLuaSync()
        {
            _syncTimer.Stop();
            if (_luaSync != null)
                _syncTimer.Start();
            ModelingAvailabilityChanged?.Invoke();
        }

        private void SynchronizeLua()
        {
            _syncTimer.Stop();
            if (_luaSync == null)
                return;

            string source = LuaSource.Text;
            var analysis = LuaSource.IsEditing
                ? _luaDiagnostics.Analyze(source)
                : LuaAnalysis.FromError("Исходник Lua недоступен.");
            ShowLuaAnalysis(source, analysis);
        }

        private void SynchronizeLuaIfChanged(string source)
        {
            if (!_luaSync.IsCurrent(source))
                SynchronizeLua();
        }

        private void ShowLuaAnalysis(string source, LuaAnalysis analysis)
        {
            _syncTimer.Stop();
            _luaSync.Refresh(source, analysis);
            ConstructionsChanged?.Invoke(_luaSync.Model, _luaSync.Status);
        }

        internal double[] GetEditableBlock(Guid id)
        {
            if (_luaSync == null || !LuaSource.IsEditing)
                return null;
            SynchronizeLuaIfChanged(LuaText);
            return _luaSync.GetEditableBlock(LuaText, id);
        }

        internal bool TryApplyBlock(string expectedText, Guid? id, double[] values, out Guid? resultId, out string error)
        {
            resultId = null;
            string source = LuaText;
            if (_luaSync == null || !LuaSource.IsEditing || source != expectedText)
            {
                error = "Текст Lua изменился после открытия карточки. Черновик сохранён. Отмените построение и откройте карточку заново.";
                return false;
            }

            SynchronizeLuaIfChanged(source);

            string candidate = _luaSync.MakeBlockEdit(source, id, values, out var name);
            if (candidate == null)
            {
                error = "Для текущего Lua нельзя безопасно применить построение. Проверьте синтаксис и связанные параметры.";
                return false;
            }

            var analysis = _luaDiagnostics.Analyze(candidate);
            int index = Array.FindIndex(analysis.Constructions, entry =>
                entry.Name == name && entry.Operation == "CreateBlock");
            if (analysis.Diagnostic != null || index < 0 ||
                !values.SequenceEqual(LuaConstructionSync.GetBlockValues(analysis.Constructions[index]))
                || (!id.HasValue && (analysis.PublishedSolids == null || !analysis.PublishedSolids.Contains(index))))
            {
                error = "Построение не удалось связать с Lua. Черновик сохранён.";
                return false;
            }

            var selection = new TemplateSelection(TemplateSelectionKind.Construction, name);
            if (!TryCommitModelingChange(source, candidate, analysis, id.HasValue ? selection : (TemplateSelection?)null,
                selection, out error))
                return false;

            resultId = _luaSync.Model.Nodes.First(node => node.Name == name && node.Output == ConstructionOutput.Solid).Id;
            error = "";
            return true;
        }

        internal bool CanRemoveConstruction(Guid id) =>
            LuaSource.IsEditing && _luaSync?.CanRemove(LuaText, id) == true;

        internal bool TryRemoveConstruction(Guid id, out string error)
        {
            string source = LuaText;
            error = "Выберите распознанное построение в актуальном дереве.";
            if (!CanRemoveConstruction(id))
                return false;

            var candidate = _luaSync.MakeRemoval(source, id, out error);
            if (candidate == null)
                return false;

            var analysis = _luaDiagnostics.Analyze(candidate);
            if (!_luaSync.MatchesRemoval(id, analysis))
            {
                error = "Удаление изменит связанные построения. Проверьте Lua и публикацию геометрии.";
                return false;
            }

            var selection = new TemplateSelection(TemplateSelectionKind.Construction, _luaSync.Model.GetNode(id).Name);
            return TryCommitModelingChange(source, candidate, analysis, selection, null, out error);
        }

        private bool TryCommitModelingChange(string source, string candidate, LuaAnalysis analysis,
            TemplateSelection? undoSelection, TemplateSelection? redoSelection, out string error)
        {
            if (!LuaSource.TrySaveText(candidate, out error, resetTextUndo: true))
                return false;
            _history.Record(TemplateFile.Script, source, candidate, undoSelection, redoSelection);
            ShowLuaAnalysis(candidate, analysis);
            return true;
        }

        internal Guid? FindConstruction(string name) =>
            _luaSync.Model.Nodes.FirstOrDefault(node => node.Name == name)?.Id;

        internal bool TryEditLuaNumber(string expectedText, Guid nodeId, int argumentIndex, double value)
        {
            string source = LuaSource.Text;
            if (_luaSync == null || !LuaSource.IsEditing || source != expectedText ||
                !_luaSync.TryGetNumberEdit(source, nodeId, argumentIndex, value, out var range, out var replacement))
                return false;

            LuaSource.ReplaceText(range.Start, range.Length, replacement);
            SynchronizeLua();
            return true;
        }
    }
}
