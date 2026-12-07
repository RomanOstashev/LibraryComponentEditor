using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane : TabControl
    {
        private readonly LuaDiagnostics _luaDiagnostics = new LuaDiagnostics();
        private IEnumerable<SourceTextEditor> Editors => Items.Cast<TabItem>().Select(tab => (SourceTextEditor)tab.Content);
        private bool HasChanges => Editors.Any(editor => editor.HasChanges);

        internal event Action ParametersSaved;

        public SourceEditorPane()
        {
            InitializeComponent();
            ParametersSource.SourceSaved += () => ParametersSaved?.Invoke();
        }

        internal void OpenTemplate(string parametersPath)
        {
            ParametersSource.Open(parametersPath, SourceLanguages.JsonHighlighting, ParametersDocument.SaveSource);
            LuaSource.Open(StyleTemplateFiles.GetScriptPath(parametersPath), SourceLanguages.LuaHighlighting,
                AtomicFile.ReplaceText, _luaDiagnostics.Check);
            ParametersDocument.Saved -= ParametersFileSaved;
            ParametersDocument.Saved += ParametersFileSaved;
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
