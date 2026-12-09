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
