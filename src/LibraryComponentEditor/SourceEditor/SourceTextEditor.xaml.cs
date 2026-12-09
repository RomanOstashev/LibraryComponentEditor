using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
        private string _status;
        private Action<string, string, string> _write;
        private Func<string, string> _diagnostic;

        internal bool HasChanges => _savedText != null && Code.Text != _savedText;
        internal string Text => Code.Text;
        internal bool IsEditing => _savedText != null && !Code.IsReadOnly;
        internal event Action SourceSaved;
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

        internal void Open(string path, IHighlightingDefinition highlighting, Action<string, string, string> write,
            Func<string, string> diagnostic = null)
        {
            _path = path;
            _savedText = null;
            Code.Text = "";
            Code.SyntaxHighlighting = highlighting;
            Code.IsReadOnly = true;
            _write = write;
            _diagnostic = diagnostic;
            Reload();
        }

        internal void ReplaceText(int offset, int length, string replacement)
        {
            Code.Document.Replace(offset, length, replacement);
        }

        internal void Refresh(string path = null)
        {
            if (_path != null && (path == null || string.Equals(path, _path, StringComparison.OrdinalIgnoreCase)))
                Reload(preserveDraft: true);
        }

        private void Reload(bool preserveDraft = false)
        {
            try
            {
                string diskText = File.ReadAllText(_path);
                if (preserveDraft)
                {
                    if (diskText == _savedText)
                        return;
                    if (HasChanges)
                    {
                        _status = "Файл изменился на диске. Правки остались в редакторе.";
                        UpdateStatus();
                        return;
                    }
                }
                ShowText(diskText);
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                _status = "Не удалось прочитать файл. " + error.Message;
                UpdateStatus();
            }
        }

        private void ShowText(string text)
        {
            int offset = Code.CaretOffset;
            _savedText = text;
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

            string text = Code.Text;
            try
            {
                string diagnostic = _diagnostic?.Invoke(text);
                _write(_path, _savedText, text);
                _savedText = text;
                _status = diagnostic ?? "";
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                _status = "Не удалось сохранить. " + error.Message;
                UpdateStatus();
                return false;
            }
            UpdateStatus();
            SourceSaved?.Invoke();
            return true;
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
