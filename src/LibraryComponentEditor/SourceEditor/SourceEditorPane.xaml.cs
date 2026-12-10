using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane : TabControl
    {
        private readonly LuaDiagnostics _luaDiagnostics = new LuaDiagnostics();
        private readonly TemplateHistory _history = new TemplateHistory();
        private readonly DispatcherTimer _syncTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        private LuaConstructionSync _luaSync;
        private bool _closed;
        private IEnumerable<SourceTextEditor> Editors => Items.Cast<TabItem>().Select(tab => (SourceTextEditor)tab.Content);
        private bool HasChanges => Editors.Any(editor => editor.HasChanges);

        internal event Action ParametersSaved;
        internal event Action<ConstructionModel, string> ConstructionsChanged;
        internal event Action ModelingAvailabilityChanged;
        internal string LuaText => LuaSource.Text;
        internal bool ContainsTextInput(object origin) => Editors.Any(editor => editor.ContainsTextInput(origin));
        internal bool UndoChangesGeometry => _history.LastFile == TemplateFile.Script;
        internal bool CanUndoTemplate => UndoChangesGeometry
            ? LuaSource.IsEditing && _history.CanUndo(TemplateFile.Script, LuaText)
            : ParametersSource.IsEditing && !ParametersSource.HasChanges
                && _history.CanUndo(TemplateFile.Parameters, ParametersSource.Text);
        internal IEnumerable<KeyValuePair<Guid, double[]>> ResultBlocks =>
            _luaSync?.ResultBlocks ?? Enumerable.Empty<KeyValuePair<Guid, double[]>>();

        public SourceEditorPane()
        {
            InitializeComponent();
            ParametersSource.SourceSaved += () =>
            {
                ParametersSaved?.Invoke();
                ModelingAvailabilityChanged?.Invoke();
            };
            ParametersSource.TextChanged += () => ModelingAvailabilityChanged?.Invoke();
            LuaSource.TextChanged += ScheduleLuaSync;
            _syncTimer.Tick += (sender, args) => SynchronizeLua();
        }

        internal void OpenTemplate(StyleTemplate template)
        {
            _syncTimer.Stop();
            _luaSync = new LuaConstructionSync();
            _history.Clear();
            ParametersSource.Open(template.ParametersPath, template.Parameters, SourceLanguages.JsonHighlighting, ParametersDocument.SaveSource);
            LuaSource.Open(template.ScriptPath, template.Script, SourceLanguages.LuaHighlighting,
                AtomicFile.ReplaceText, _luaDiagnostics.Check);
            SynchronizeLua();
            ParametersDocument.Saved -= ParametersFileSaved;
            ParametersDocument.Saved += ParametersFileSaved;
        }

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
            if (!_luaSync.IsCurrent(LuaText))
                SynchronizeLua();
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

            if (!_luaSync.IsCurrent(source))
                SynchronizeLua();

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

            if (!TryCommitModelingChange(source, candidate, analysis, id.HasValue ? name : null, out error))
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

            return TryCommitModelingChange(source, candidate, analysis, _luaSync.Model.GetNode(id).Name, out error);
        }

        private bool TryCommitModelingChange(string source, string candidate, LuaAnalysis analysis, string selection, out string error)
        {
            if (!LuaSource.TrySaveText(candidate, out error, resetTextUndo: true))
                return false;
            _history.Record(TemplateFile.Script, source, candidate, selection);
            ShowLuaAnalysis(candidate, analysis);
            return true;
        }

        internal void RecordParametersChange(string before, string after)
        {
            _history.Record(TemplateFile.Parameters, before, after);
            ParametersSource.Refresh();
            ModelingAvailabilityChanged?.Invoke();
        }

        internal bool TryUndoTemplate(out Guid? selection, out string error)
        {
            selection = null;
            error = "Нет принятой правки, которую можно отменить для текущего состояния шаблона.";
            if (!CanUndoTemplate)
                return false;

            var change = _history.LastChange;
            if (change.File == TemplateFile.Parameters)
            {
                if (!ParametersSource.TrySaveText(change.Before, out error, resetTextUndo: true))
                    return false;
                _history.RemoveLast();
                ModelingAvailabilityChanged?.Invoke();
                return true;
            }

            var analysis = _luaDiagnostics.Analyze(change.Before);
            if (analysis.Diagnostic != null)
            {
                error = analysis.Diagnostic;
                return false;
            }
            if (!LuaSource.TrySaveText(change.Before, out error, resetTextUndo: true))
                return false;
            _history.RemoveLast();
            ShowLuaAnalysis(change.Before, analysis);
            selection = _luaSync.Model.Nodes.FirstOrDefault(node => node.Name == change.Selection)?.Id;
            return true;
        }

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

        internal void Refresh()
        {
            if (_closed)
                return;
            foreach (var editor in Editors)
                editor.Refresh();
        }

        internal bool ConfirmTemplateChange()
        {
            return !HasChanges || ConfirmationWindow.Confirm(this, "Несохранённые изменения",
                "Есть несохранённые правки исходного кода. Отбросить их?", "Отбросить");
        }

        internal bool ConfirmClose()
        {
            if (!HasChanges)
                return true;

            var choice = ConfirmationWindow.Choose(this, "Несохранённые изменения",
                "Вы хотите сохранить изменения исходного кода?", "Сохранить", "Не сохранять");
            return choice == ConfirmationChoice.Alternate || (choice == ConfirmationChoice.Confirm && TrySave());
        }

        private bool TrySave()
        {
            foreach (TabItem tab in Items)
            {
                if (((SourceTextEditor)tab.Content).TrySave())
                    continue;

                SelectedItem = tab;
                return false;
            }

            return true;
        }

        internal void Close()
        {
            if (_closed)
                return;
            _closed = true;
            ParametersDocument.Saved -= ParametersFileSaved;
            _syncTimer.Stop();
            _luaSync = null;
            _history.Clear();
            _luaDiagnostics.Dispose();
        }

        private void ParametersFileSaved(string path)
        {
            if (_closed || Dispatcher.HasShutdownStarted)
                return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (!_closed)
                    ParametersSource.Refresh(path);
            }));
        }

        protected override void OnSelectionChanged(SelectionChangedEventArgs args)
        {
            base.OnSelectionChanged(args);
            if (_closed || !ReferenceEquals(this, args.OriginalSource))
                return;

            (SelectedContent as SourceTextEditor)?.Refresh();
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
