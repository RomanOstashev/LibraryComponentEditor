using System;
using System.Windows;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.Stdl;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private RstBuilderSettings _rstBuilderSettings = new RstBuilderSettings();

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

        private void CheckStdlSources(object sender, RoutedEventArgs args)
        {
            var paths = SourcesPane.SavedSourcePaths;
            if (_closing || _closed || !paths.HasValue)
                return;

            string builder = ReadRstBuilderPath(out _);
            if (!RstBuilderSettings.IsAvailable(builder))
                builder = SelectRstBuilderPath();
            if (builder == null || _closing || _closed)
                return;

            new StdlValidationWindow(builder, paths.Value.Parameters, paths.Value.Script,
                SourcesPane.HasUnsavedSources || HasDraftChanges) { Owner = this }.ShowDialog();
        }
    }
}
