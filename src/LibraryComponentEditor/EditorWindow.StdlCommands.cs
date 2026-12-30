using System;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.Stdl;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private RstBuilderSettings _rstBuilderSettings = new RstBuilderSettings();
        // Keep the native chooser behind a narrow callback, so UI regression checks
        // can exercise the same Export command without depending on the OS dialog layout.
        private Func<SaveFileDialog, bool> _chooseRstFile;

        private void InitializeStdlCommands()
        {
            _chooseRstFile = dialog => dialog.ShowDialog(this) == true;
            SourcesPane.Validation.ValidationRequested += CheckStdlSources;
            SourcesPane.Validation.OperationAvailabilityChanged += available => ExportRstButton.IsEnabled = available;
        }

        private void OpenSettings(object sender, RoutedEventArgs args) => SelectRstBuilderPath();

        private string ReadRstBuilderPath(out string error)
        {
            error = null;
            try { return _rstBuilderSettings.ReadPath(); }
            catch (Exception exception) when (FileErrors.IsExpected(exception))
            {
                error = "Не удалось прочитать настройки. " + exception.Message;
                return "";
            }
        }

        private string SelectRstBuilderPath()
        {
            string path = ReadRstBuilderPath(out string error);
            var dialog = new RstBuilderSettingsWindow(_rstBuilderSettings, path, error) { Owner = this };
            return dialog.ShowDialog() == true ? dialog.BuilderPath : null;
        }

        private void CheckStdlSources() => RunStdlOperation(false);

        private void ExportRst(object sender, RoutedEventArgs args) => RunStdlOperation(true);

        private void RunStdlOperation(bool export)
        {
            var paths = SourcesPane.SavedSourcePaths;
            if (_closing || _closed || !paths.HasValue || !SourcesPane.Validation.CanRun)
                return;

            string builder = ReadRstBuilderPath(out _);
            if (!RstBuilderSettings.IsAvailable(builder))
                builder = SelectRstBuilderPath();
            if (builder == null || _closing || _closed)
                return;

            RstExportTarget target = null;
            if (export)
            {
                var dialog = new SaveFileDialog
                {
                    Title = "Экспорт RST",
                    Filter = "Шаблон стиля Renga (*.rst)|*.rst",
                    DefaultExt = ".rst",
                    AddExtension = true,
                    CheckPathExists = true,
                    OverwritePrompt = false,
                    FileName = "category.rst",
                    InitialDirectory = Path.GetDirectoryName(paths.Value.Parameters)
                };
                if (!_chooseRstFile(dialog) || _closing || _closed)
                    return;
                try
                {
                    target = new RstExportTarget(dialog.FileName);
                    if (target.Exists && !ConfirmationWindow.Confirm(this, "Заменить RST?",
                        $"Файл RST уже существует:\n{target.Path}\nЗаменить файл только после успешной сборки нового RST?", "Заменить"))
                        return;
                }
                catch (Exception error) when (FileErrors.IsExpected(error) || error is ArgumentException || error is NotSupportedException)
                {
                    SourcesPane.SelectedItem = SourcesPane.ValidationTab;
                    SourcesPane.Validation.ReportStartFailure(true, error);
                    return;
                }
                SourcesPane.SelectedItem = SourcesPane.ValidationTab;
            }

            SourcesPane.Validation.StartOperation(builder, paths.Value.Parameters, paths.Value.Script,
                SourcesPane.HasUnsavedSources || HasDraftChanges, target);
        }
    }
}
