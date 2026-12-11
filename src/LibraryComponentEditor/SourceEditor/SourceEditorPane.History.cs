using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        private readonly TemplateHistory _history = new TemplateHistory();

        internal void RecordParametersChange(string before, string after, TemplateSelection? undoSelection,
            TemplateSelection? redoSelection)
        {
            _history.Record(TemplateFile.Parameters, before, after, undoSelection, redoSelection);
            ParametersSource.Refresh();
            ModelingAvailabilityChanged?.Invoke();
        }

        private void DiscardRedo()
        {
            _history.DiscardRedo();
            ModelingAvailabilityChanged?.Invoke();
        }

        private TemplateFile? HistoryFile(bool redo) => redo ? _history.NextFile : _history.LastFile;

        private SourceTextEditor EditorFor(TemplateFile file) => file == TemplateFile.Script ? LuaSource : ParametersSource;

        internal bool HistoryChangesGeometry(bool redo) => HistoryFile(redo) == TemplateFile.Script;

        internal bool CanMoveHistory(bool redo)
        {
            var file = HistoryFile(redo);
            if (!file.HasValue)
                return false;
            var editor = EditorFor(file.Value);
            return editor.IsEditing && !editor.HasChanges
                && (redo ? _history.CanRedo(file.Value, editor.Text) : _history.CanUndo(file.Value, editor.Text));
        }

        internal bool TryMoveHistory(bool redo, out TemplateSelection? selection, out string error)
        {
            selection = null;
            error = "История недоступна для текущего состояния шаблона.";
            if (!CanMoveHistory(redo))
                return false;

            var change = _history.GetChange(redo);
            bool script = change.File == TemplateFile.Script;
            var analysis = script ? _luaDiagnostics.Analyze(change.Text) : null;
            if (analysis?.Diagnostic != null)
            {
                error = analysis.Diagnostic;
                return false;
            }

            var editor = EditorFor(change.File);
            if (!editor.TrySaveText(change.Text, out error, resetTextUndo: true))
                return false;

            _history.MoveChange(redo);
            if (script)
                ShowLuaAnalysis(change.Text, analysis);
            else
                ModelingAvailabilityChanged?.Invoke();
            selection = change.Selection;
            return true;
        }
    }
}
