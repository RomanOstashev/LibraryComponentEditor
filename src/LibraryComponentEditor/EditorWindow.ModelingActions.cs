using System.Windows;
using System.Windows.Controls.Primitives;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private bool CanRunModelingAction => !_closing && !_closed && ModelingDraft.Draft?.HasChanges != true;
        private bool CanMoveHistory(bool redo) => !_closing && !_closed && SourcesPane.CanMoveHistory(redo)
            && (!SourcesPane.HistoryChangesGeometry(redo) || CanRunModelingAction);

        private void UpdateModelingActions()
        {
            var id = Constructions.SelectedNodeId;
            RemoveConstructionButton.IsEnabled = CanRunModelingAction && id.HasValue && SourcesPane.CanRemoveConstruction(id.Value);
            UndoModelingButton.IsEnabled = CanMoveHistory(false);
            RedoModelingButton.IsEnabled = CanMoveHistory(true);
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

        private bool CanMoveHistoryFrom(object origin, bool redo) =>
            CanMoveHistory(redo) && !(origin is TextBoxBase)
            && !SourcesPane.ContainsTextInput(origin);

        private void RequestModelingUndo(object sender, RoutedEventArgs args) => MoveHistory(false);
        private void RequestModelingRedo(object sender, RoutedEventArgs args) => MoveHistory(true);

        private void MoveHistory(bool redo)
        {
            if (!CanMoveHistory(redo))
                return;
            bool geometryChanged = SourcesPane.HistoryChangesGeometry(redo);
            if (!SourcesPane.TryMoveHistory(redo, out var selection, out string error))
            {
                ShowConstructionStatus(error);
                return;
            }

            if (geometryChanged)
            {
                ShowModelingDraft(null);
                var id = selection.HasValue ? SourcesPane.FindConstruction(selection.Value.Name) : null;
                RestoreConstructionSelection(id, templateSelected: !id.HasValue);
            }
            else if (selection?.Kind == TemplateSelectionKind.Parameters)
                ParameterLists.RestoreSelection(selection.Value);
            else if (selection?.Kind == TemplateSelectionKind.Port)
                Ports.RestoreSelection(selection.Value);
        }

        private void ShowConstructionStatus(string status)
        {
            ConstructionSourceStatus.Text = status;
            ConstructionSourceStatus.Visibility = string.IsNullOrEmpty(status) ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
