using System.Windows;
using System.Windows.Controls.Primitives;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private bool CanRunModelingAction => !_closing && !_closed && ModelingDraft.Draft?.HasChanges != true;

        private void UpdateModelingActions()
        {
            var id = Constructions.SelectedNodeId;
            RemoveConstructionButton.IsEnabled = CanRunModelingAction && id.HasValue && SourcesPane.CanRemoveConstruction(id.Value);
            UndoModelingButton.IsEnabled = CanRunModelingAction && SourcesPane.CanUndoModeling;
        }

        private void RequestConstructionRemoval(object sender, RoutedEventArgs args)
        {
            var id = Constructions.SelectedNodeId;
            if (!CanRunModelingAction || !id.HasValue)
                return;
            if (!SourcesPane.TryRemoveConstruction(id.Value, out string error))
            {
                ShowConstructionStatus(error);
                return;
            }

            ShowModelingDraft(null);
            RestoreConstructionSelection(null, templateSelected: true);
        }

        private bool CanUndoModelingFrom(object origin) =>
            CanRunModelingAction && SourcesPane.CanUndoModeling && !(origin is TextBoxBase)
            && !SourcesPane.ContainsTextInput(origin);

        private void RequestModelingUndo(object sender, RoutedEventArgs args) => UndoModeling();

        private void UndoModeling()
        {
            if (!CanRunModelingAction || !SourcesPane.CanUndoModeling)
                return;
            if (!SourcesPane.TryUndoModeling(out var selection, out string error))
            {
                ShowConstructionStatus(error);
                return;
            }

            ShowModelingDraft(null);
            RestoreConstructionSelection(selection, templateSelected: !selection.HasValue);
        }

        private void ShowConstructionStatus(string status)
        {
            ConstructionSourceStatus.Text = status;
            ConstructionSourceStatus.Visibility = string.IsNullOrEmpty(status) ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
