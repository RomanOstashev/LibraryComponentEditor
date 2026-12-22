using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Highlighting;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceTextEditor : UserControl
    {
        public static readonly RoutedCommand DiscardChangesCommand =
            new RoutedCommand(nameof(DiscardChangesCommand), typeof(SourceTextEditor));

        private string _path;
        private string _savedText;
        private string _observedDiskText;
        private string _status;
        private Action<string, string, string> _write;
        private Func<string, string> _diagnostic;

        internal bool HasChanges => _savedText != null && Code.Text != _savedText;
        internal string Text => Code.Text;
        internal string SavedText => _savedText;
        internal bool IsEditing => _savedText != null && !Code.IsReadOnly;
        internal bool ContainsTextInput(object origin) =>
            origin is Visual visual && (ReferenceEquals(Code, visual) || Code.IsAncestorOf(visual));
        internal event Action SourceSaved;
        internal event Action SourceReloaded;
        internal event Action SourceConflictDetected;
        internal event Action ManualSaveCompleted;
        internal event Action TextChanged;

        public SourceTextEditor()
        {
            InitializeComponent();
            Code.Options.ConvertTabsToSpaces = true;
            Code.TextChanged += (sender, args) =>
            {
                UpdateStatus();
                TextChanged?.Invoke();
            };
            UpdateStatus();
        }

        internal void Open(string path, string text, IHighlightingDefinition highlighting, Action<string, string, string> write,
            Func<string, string> diagnostic = null)
        {
            _path = path;
            Code.SyntaxHighlighting = highlighting;
            _write = write;
            _diagnostic = diagnostic;
            ShowText(text);
            Code.Document.UndoStack.ClearAll();
        }

        internal void ReplaceText(int offset, int length, string replacement)
        {
            Code.Document.Replace(offset, length, replacement);
        }

        internal bool Refresh(string path = null) =>
            _path != null && (path == null || string.Equals(path, _path, StringComparison.OrdinalIgnoreCase))
                && Reload(preserveDraft: true);

        private bool Reload(bool preserveDraft = false)
        {
            try
            {
                string diskText = File.ReadAllText(_path);
                if (preserveDraft)
                {
                    if (diskText == _savedText)
                    {
                        _observedDiskText = diskText;
                        return true;
                    }
                    if (HasChanges)
                    {
                        _status = "Файл изменился на диске. Правки остались в редакторе.";
                        UpdateStatus();
                        if (diskText != _observedDiskText)
                        {
                            _observedDiskText = diskText;
                            SourceConflictDetected?.Invoke();
                        }
                        return false;
                    }
                }
                ShowText(diskText);
                SourceReloaded?.Invoke();
                return true;
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                _status = "Не удалось прочитать файл. " + error.Message;
                UpdateStatus();
                return false;
            }
        }

        private void ShowText(string text)
        {
            int offset = Code.CaretOffset;
            _savedText = _observedDiskText = text;
            _status = _diagnostic?.Invoke(text);
            Code.Text = text;
            Code.CaretOffset = Math.Min(offset, text.Length);
            Code.IsReadOnly = false;
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            FileLabel.Text = _path == null ? "Создайте шаблон стиля" : Path.GetFileName(_path) + (HasChanges ? " *" : "");
            SourceStatus.Text = _status ?? "";
            CommandManager.InvalidateRequerySuggested();
        }

        private void CanApplyChanges(object sender, CanExecuteRoutedEventArgs args)
        {
            args.CanExecute = HasChanges;
            args.Handled = true;
        }

        private void SaveSource(object sender, ExecutedRoutedEventArgs args)
        {
            args.Handled = true;
            TrySave();
        }

        internal bool TrySave()
        {
            if (!HasChanges)
                return true;
            if (!TrySaveText(Text, out _))
                return false;
            ManualSaveCompleted?.Invoke();
            return true;
        }

        internal bool TrySaveText(string text, out string message, bool resetTextUndo = false)
        {
            string diagnostic;
            try
            {
                diagnostic = _diagnostic?.Invoke(text);
                _write(_path, _savedText, text);
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                _status = message = "Не удалось сохранить. " + error.Message;
                UpdateStatus();
                return false;
            }

            _savedText = _observedDiskText = text;
            _status = diagnostic ?? "";
            if (Code.Text != text)
            {
                ReplaceChangedText(text);
                // Changes saved by modeling commands have their own history.
                if (resetTextUndo)
                    Code.Document.UndoStack.ClearAll();
            }
            UpdateStatus();
            SourceSaved?.Invoke();
            message = "";
            return true;
        }

        private void ReplaceChangedText(string text)
        {
            string previous = Code.Text;
            // A single replacement preserves the surrounding text and gives AvalonEdit one undo step.
            int start = 0, end = 0;
            while (start < previous.Length && start < text.Length && previous[start] == text[start])
                start++;
            while (end < previous.Length - start && end < text.Length - start
                && previous[previous.Length - 1 - end] == text[text.Length - 1 - end])
                end++;
            ReplaceText(start, previous.Length - start - end, text.Substring(start, text.Length - start - end));
        }

        private void DiscardChanges(object sender, ExecutedRoutedEventArgs args)
        {
            args.Handled = true;
            if (HasChanges && ConfirmationWindow.Confirm(this, Path.GetFileName(_path),
                "Удалить все несохраненные изменения?", "Удалить"))
            {
                Reload();
            }
        }
    }
}
