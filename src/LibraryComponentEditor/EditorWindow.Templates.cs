using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.StyleContext;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private string _parametersPath;

        private void OpenNewStyleDialog(object sender, RoutedEventArgs args)
        {
            if (!ConfirmDeferredDraftDiscard() || !SourcesPane.ConfirmTemplateChange())
                return;

            var dialog = new NewStyleTemplateWindow { Owner = this };
            if (dialog.ShowDialog() != true)
                return;

            ShowTemplate(dialog.Template);
        }

        private void OpenExistingStyleDialog(object sender, RoutedEventArgs args)
        {
            if (!ConfirmDeferredDraftDiscard() || !SourcesPane.ConfirmTemplateChange())
                return;

            string folder;
            try
            {
                string initialFolder = _parametersPath == null ? null : Path.GetDirectoryName(_parametersPath);
                folder = FolderPicker.Show(new WindowInteropHelper(this).Handle, initialFolder);
            }
            catch (Exception error) when (error is COMException || FileErrors.IsExpected(error))
            {
                ShowTemplateOpenError("Не удалось выбрать папку. " + error.Message);
                return;
            }

            if (folder != null && !TryOpenTemplate(folder, out string message))
                ShowTemplateOpenError(message);
        }

        private void ShowTemplateOpenError(string message)
        {
            MessageBox.Show(this, message, "Открытие шаблона стиля", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        internal bool TryOpenTemplate(string folder, out string message)
        {
            StyleTemplate template;
            try
            {
                template = StyleTemplateFiles.Load(folder);
            }
            catch (Exception error) when (FileErrors.IsExpected(error) || error is ArgumentException || error is NotSupportedException)
            {
                message = "Не удалось открыть шаблон. " + error.Message;
                return false;
            }
            ShowTemplate(template);
            message = "";
            return true;
        }

        private void ShowTemplate(StyleTemplate template)
        {
            ResetBodyBounds();
            ShowModelingDraft(null);
            ResetSceneVisibility();
            _parametersPath = template.ParametersPath;
            ShowInspector(template.Metadata);
            SizeTrials.Reset();
            SourcesPane.OpenTemplate(template);
            StyleMetadataEditor.LoadObjectContext(template.Script, SourcesPane.ReadObjectFeatures,
                SourcesPane.ReadDraftPortFeatures, SaveObjectType);
            RestoreConstructionSelection(null, clearSelection: true);
            InspectorTabs.SelectedItem = MetadataTab;
            ModelingTools.Visibility = Visibility.Visible;
        }

        private void SaveObjectType(RengaObjectType type)
        {
            if (!CanRunModelingAction)
                throw new IOException("Завершите или отмените текущее построение.");
            SourcesPane.SaveObjectType(type);
        }

        private void ShowInspector(StyleMetadata metadata)
        {
            StyleMetadataEditor.SetTemplate(_parametersPath, metadata);
            ParameterLists.SetTemplate(_parametersPath);
            Ports.SetTemplate(_parametersPath);
        }

        private void ReloadInspector()
        {
            ShowInspector(StyleTemplateFiles.ReadMetadata(_parametersPath));
        }
    }
}
