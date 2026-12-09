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
        private readonly DispatcherTimer _syncTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        private LuaConstructionSync _luaSync;
        private IEnumerable<SourceTextEditor> Editors => Items.Cast<TabItem>().Select(tab => (SourceTextEditor)tab.Content);
        private bool HasChanges => Editors.Any(editor => editor.HasChanges);

        internal event Action ParametersSaved;
        internal event Action<ConstructionModel, string> ConstructionsChanged;
        internal string LuaText => LuaSource.Text;
        internal IEnumerable<KeyValuePair<Guid, double[]>> ResultBlocks =>
            _luaSync?.ResultBlocks ?? Enumerable.Empty<KeyValuePair<Guid, double[]>>();

        public SourceEditorPane()
        {
            InitializeComponent();
            ParametersSource.SourceSaved += () => ParametersSaved?.Invoke();
            LuaSource.TextChanged += ScheduleLuaSync;
            _syncTimer.Tick += (sender, args) => SynchronizeLua();
        }

        internal void OpenTemplate(string parametersPath)
        {
            _syncTimer.Stop();
            _luaSync = new LuaConstructionSync();
            ParametersSource.Open(parametersPath, SourceLanguages.JsonHighlighting, ParametersDocument.SaveSource);
            LuaSource.Open(StyleTemplateFiles.GetScriptPath(parametersPath), SourceLanguages.LuaHighlighting,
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

            // One document edit gives AvalonEdit one undo step. Keep the existing save flow.
            if (candidate != source)
            {
                int start = 0, end = 0;
                while (start < source.Length && start < candidate.Length && source[start] == candidate[start])
                    start++;
                while (end < source.Length - start && end < candidate.Length - start
                    && source[source.Length - 1 - end] == candidate[candidate.Length - 1 - end])
                    end++;
                LuaSource.ReplaceText(start, source.Length - start - end,
                    candidate.Substring(start, candidate.Length - start - end));
            }
            SynchronizeLua();

            resultId = _luaSync.Model.Nodes.First(node => node.Name == name && node.Output == ConstructionOutput.Solid).Id;
            error = "";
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
            ParametersDocument.Saved -= ParametersFileSaved;
            _syncTimer.Stop();
            _luaSync = null;
            _luaDiagnostics.Dispose();
        }

        private void ParametersFileSaved(string path)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => ParametersSource.Refresh(path)));
        }

        protected override void OnSelectionChanged(SelectionChangedEventArgs args)
        {
            base.OnSelectionChanged(args);
            if (!ReferenceEquals(this, args.OriginalSource))
                return;

            (SelectedContent as SourceTextEditor)?.Refresh();
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
