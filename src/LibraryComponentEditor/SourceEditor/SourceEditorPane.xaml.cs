using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane : TabControl
    {
        private bool _closed;
        private StyleTemplate _template;
        private string _modelParameters;
        private IEnumerable<SourceTextEditor> Editors => Items.Cast<TabItem>().Select(tab => tab.Content).OfType<SourceTextEditor>();
        private bool HasChanges => Editors.Any(editor => editor.HasChanges);

        internal bool HasUnsavedSources => HasChanges;
        internal (string Parameters, string Script)? SavedSourcePaths => _template == null
            ? ((string, string)?)null : (_template.ParametersPath, _template.ScriptPath);

        internal event Action ParametersSaved;
        internal event Action<string> ObjectContextSourceChanged;
        internal event Action ParametersDraftChanged;
        internal event Action ModelingAvailabilityChanged;
        internal bool ContainsTextInput(object origin) => Editors.Any(editor => editor.ContainsTextInput(origin));

        public SourceEditorPane()
        {
            InitializeComponent();
            Validation.OperationAvailabilityChanged += available => CheckStdlButton.IsEnabled = available;
            ParametersSource.SourceSaved += () =>
            {
                Validation.MarkSourcesChanged();
                RefreshParameterValues();
                ParametersSaved?.Invoke();
                NotifyObjectContextSourceChanged();
                ModelingAvailabilityChanged?.Invoke();
            };
            ParametersSource.SourceReloaded += Validation.MarkSourcesChanged;
            ParametersSource.SourceReloaded += NotifyObjectContextSourceChanged;
            ParametersSource.TextChanged += () =>
            {
                ParametersDraftChanged?.Invoke();
                ModelingAvailabilityChanged?.Invoke();
            };
            ParametersSource.ManualSaveCompleted += DiscardRedo;
            LuaSource.ManualSaveCompleted += DiscardRedo;
            LuaSource.SourceSaved += Validation.MarkSourcesChanged;
            LuaSource.SourceSaved += NotifyObjectContextSourceChanged;
            LuaSource.SourceReloaded += Validation.MarkSourcesChanged;
            LuaSource.SourceReloaded += NotifyObjectContextSourceChanged;
            LuaSource.TextChanged += ScheduleLuaSync;
            _syncTimer.Tick += (sender, args) => SynchronizeLua();
        }

        private void NotifyObjectContextSourceChanged() => ObjectContextSourceChanged?.Invoke(LuaSource.SavedText);

        internal void OpenTemplate(StyleTemplate template)
        {
            _syncTimer.Stop();
            Validation.Reset(true);
            _template = template;
            _modelParameters = null;
            _luaDocument = new LuaConstructionDocument(_luaDiagnostics, PreservesValidMesh);
            _history.Clear();
            ParametersSource.Open(template.ParametersPath, template.Parameters, SourceLanguages.JsonHighlighting, ParametersDocument.SaveSource);
            LuaSource.Open(template.ScriptPath, template.Script, SourceLanguages.LuaHighlighting,
                AtomicFile.ReplaceScriptText, _luaDiagnostics.Check);
            RefreshParameterValues();
            ParametersDocument.Saved -= ParametersFileSaved;
            ParametersDocument.Saved += ParametersFileSaved;
        }

        internal void Refresh()
        {
            if (_closed)
                return;
            foreach (var editor in Editors)
                editor.Refresh();
            Validation.MarkSourcesChanged();
            RefreshParameterValues();
        }

        internal bool ConfirmTemplateChange()
        {
            return !HasChanges || ConfirmationWindow.Confirm(this, "Несохранённые изменения",
                "При смене шаблона несохранённые изменения исходников будут потеряны. Отбросить изменения?", "Отбросить");
        }

        internal bool ConfirmClose()
        {
            if (!HasChanges)
                return true;

            var choice = ConfirmationWindow.Choose(this, "Несохранённые изменения",
                "Сохранить изменения исходников перед закрытием LCE?", "Сохранить", "Не сохранять");
            return choice == ConfirmationChoice.Alternate || (choice == ConfirmationChoice.Confirm && TrySave());
        }

        private bool TrySave()
        {
            foreach (TabItem tab in Items)
            {
                if (!(tab.Content is SourceTextEditor editor) || editor.TrySave())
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
            Validation.Reset(false);
            ParametersDocument.Saved -= ParametersFileSaved;
            _syncTimer.Stop();
            _luaDocument = null;
            _history.Clear();
            _luaDiagnostics.Dispose();
        }

        private void ParametersFileSaved(string path)
        {
            if (_closed || Dispatcher.HasShutdownStarted)
                return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (!_closed && string.Equals(path, _template?.ParametersPath, StringComparison.OrdinalIgnoreCase))
                {
                    ParametersSource.Refresh();
                    LuaSource.Refresh();
                    Validation.MarkSourcesChanged();
                    RefreshParameterValues();
                }
            }));
        }

        private void RequestStdlValidation(object sender, RoutedEventArgs args) => Validation.RequestValidation();

        protected override void OnSelectionChanged(SelectionChangedEventArgs args)
        {
            base.OnSelectionChanged(args);
            if (_closed || !ReferenceEquals(this, args.OriginalSource))
                return;

            if (SourceEditorCommands != null)
                SourceEditorCommands.Visibility = SelectedContent is SourceTextEditor ? Visibility.Visible : Visibility.Collapsed;
            if (CheckStdlButton != null)
                CheckStdlButton.Visibility = SelectedContent == Validation ? Visibility.Visible : Visibility.Collapsed;
            (SelectedContent as SourceTextEditor)?.Refresh();
            Validation?.MarkSourcesChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
