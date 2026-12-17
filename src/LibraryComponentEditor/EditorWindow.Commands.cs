using System;
using System.Linq;
using System.Windows;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private bool CanRunModelingAction => !_closing && !_closed && ModelingDraft.Draft?.HasChanges != true;
        private bool CanMoveHistory(bool redo) => !_closing && !_closed && SourcesPane.CanMoveHistory(redo)
            && (!SourcesPane.HistoryChangesGeometry(redo) || CanRunModelingAction);

        private void UpdateModelingActions()
        {
            var id = _pickedSolid ?? Constructions.SelectedEditorNodeId;
            var draft = ModelingDraft.Draft;
            var choices = draft?.SourceText == SourcesPane.LuaText ? SourcesPane.ParameterValues : null;
            ModelingDraft.SetParameterChoices(choices);
            bool canDerive = CanRunModelingAction && id.HasValue && draft?.TargetId.HasValue != false;
            ModelingTools.SetSolidActions(canDerive && SourcesPane.CanDerive(id.Value, LuaPrimitiveSignatures.ShiftOperation),
                canDerive && SourcesPane.CanDerive(id.Value, LuaPrimitiveSignatures.RotateOperation),
                canDerive && SourcesPane.CanDerive(id.Value, LuaPrimitiveSignatures.CloneOperation));
            var removal = Constructions.SelectedNodeId;
            RemoveConstructionButton.IsEnabled = CanRunModelingAction && removal.HasValue && SourcesPane.CanRemoveConstruction(removal.Value);
            UndoModelingButton.IsEnabled = CanMoveHistory(false);
            RedoModelingButton.IsEnabled = CanMoveHistory(true);
        }

        private void RequestSolidAction(string operation)
        {
            var selected = _pickedSolid ?? Constructions.SelectedEditorNodeId;
            if (!CanRunModelingAction || ModelingDraft.Draft?.TargetId.HasValue == false || !selected.HasValue
                || !SourcesPane.CanDerive(selected.Value, operation))
                return;

            if (operation != LuaPrimitiveSignatures.CloneOperation)
            {
                OpenModelingDraft(ModelingWorkspace.ConstructionDraftFactory.Create(
                    SourcesPane.LuaText, operation, inputId: selected.Value));
                return;
            }

            if (!SourcesPane.TryApplyPrimitive(SourcesPane.LuaText, operation, null, Array.Empty<double>(),
                Array.Empty<StyleParameterOption>(), out var id, out string error, inputId: selected.Value))
            {
                ShowConstructionStatus(error);
                return;
            }
            ShowModelingDraft(null);
            RestoreConstructionSelection(id);
            if (id.HasValue)
                EditPrimitive(id.Value);
        }

        private void RequestConstructionRemoval(object sender, RoutedEventArgs args)
        {
            var id = Constructions.SelectedNodeId;
            if (!CanRunModelingAction || !id.HasValue)
                return;
            var dependents = SourcesPane.GetRemovalDependents(id.Value);
            bool cascade = dependents.Length > 0;
            if (cascade && !ConfirmationWindow.Confirm(this, "Удаление построения",
                $"При удалении выбранного построения будут также удалены зависимые построения ({dependents.Length}): "
                + string.Join(", ", dependents.Select(name => $"«{name}»")) + ". Продолжить?", "Удалить"))
                return;
            if (!SourcesPane.TryRemoveConstruction(id.Value, out string error, cascade))
            {
                ShowConstructionStatus(error);
                return;
            }

            ShowModelingDraft(null);
            RestoreConstructionSelection(null, templateSelected: true);
        }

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
