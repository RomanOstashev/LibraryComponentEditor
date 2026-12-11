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
        private LuaConstructionDocument _luaDocument;

        internal event Action<ConstructionModel, string> ConstructionsChanged;
        internal string LuaText => LuaSource.Text;
        internal IEnumerable<KeyValuePair<Guid, double[]>> ResultBlocks =>
            _luaDocument?.ResultBlocks ?? Enumerable.Empty<KeyValuePair<Guid, double[]>>();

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

        internal double[] GetEditableBlock(Guid id)
        {
            if (_luaDocument == null || !LuaSource.IsEditing)
                return null;
            SynchronizeLuaIfChanged(LuaText);
            return _luaDocument.GetEditableBlock(LuaText, id);
        }

        internal bool TryApplyBlock(string expectedText, Guid? id, double[] values, out Guid? resultId, out string error)
        {
            resultId = null;
            string source = LuaText;
            if (_luaDocument == null || !LuaSource.IsEditing || source != expectedText)
            {
                error = "Текст Lua изменился после открытия карточки. Черновик сохранён. Отмените построение и откройте карточку заново.";
                return false;
            }

            SynchronizeLuaIfChanged(source);

            var change = _luaDocument.PrepareBlock(source, id, values, out error);
            if (change == null)
                return false;

            var selection = new TemplateSelection(TemplateSelectionKind.Construction, change.Name);
            if (!TryCommitModelingChange(source, change, id.HasValue ? selection : (TemplateSelection?)null,
                selection, out error))
                return false;

            resultId = FindConstruction(change.Name);
            return true;
        }

        internal bool CanRemoveConstruction(Guid id) =>
            LuaSource.IsEditing && _luaDocument?.CanRemove(LuaText, id) == true;

        internal bool TryRemoveConstruction(Guid id, out string error)
        {
            error = "Выберите распознанное построение в актуальном дереве.";
            if (!LuaSource.IsEditing || _luaDocument == null)
                return false;

            string source = LuaText;
            var change = _luaDocument.PrepareRemoval(source, id, out error);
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
