using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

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
        private LuaDiagnostics _luaDiagnostics;

        internal bool HasChanges => _savedText != null && Code.Text != _savedText;
        internal event Action SourceSaved;

        public SourceTextEditor()
        {
            InitializeComponent();
            Code.Options.ConvertTabsToSpaces = true;
            Code.TextChanged += (sender, args) => UpdateStatus();
            UpdateStatus();
        }

        internal void SetFile(string path, bool isLua)
        {
            _path = path;
            _savedText = null;
            Code.Text = "";
            Code.SyntaxHighlighting = isLua ? SourceLanguages.LuaHighlighting : SourceLanguages.JsonHighlighting;
            Code.IsReadOnly = true;
            _write = isLua ? (Action<string, string, string>)AtomicFile.ReplaceText : ParametersDocument.SaveSource;
            if (isLua && _luaDiagnostics == null)
                _luaDiagnostics = new LuaDiagnostics();
            _diagnostic = isLua ? (Func<string, string>)_luaDiagnostics.Check : null;
            Reload();
        }

        internal void Close() => _luaDiagnostics?.Dispose();

        internal void Refresh(string path = null)
        {
            if (_path == null || (path != null && !string.Equals(path, _path, StringComparison.OrdinalIgnoreCase)))
                return;

            try
            {
                string diskText = File.ReadAllText(_path);
                if (diskText == _savedText)
                    return;
                if (HasChanges)
                {
                    _status = "Файл изменился на диске. Правки остались в редакторе.";
                    UpdateStatus();
                    return;
                }
                ShowText(diskText);
            }
            catch (Exception error) when (ParametersDocument.IsFileError(error))
            {
                _status = "Не удалось прочитать файл. " + error.Message;
                UpdateStatus();
            }
        }

        private void Reload()
        {
            try
            {
                ShowText(File.ReadAllText(_path));
            }
            catch (Exception error) when (ParametersDocument.IsFileError(error))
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
            catch (Exception error) when (ParametersDocument.IsFileError(error))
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
