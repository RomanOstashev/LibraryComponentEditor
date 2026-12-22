using System;
using System.Linq;
using System.Windows;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private bool CanRunModelingAction => !_closing && !_closed && !HasDraftChanges;
        private bool CanMoveHistory(bool redo) => !_closing && !_closed && SourcesPane.CanMoveHistory(redo)
            && (!(SourcesPane.IsScriptHistoryStep(redo) || ModelingDraft.Draft?.IsPort == true) || CanRunModelingAction);

        private void UpdateModelingActions()
        {
            var draft = ModelingDraft.Draft;
            var choices = draft?.SourceText == SourcesPane.LuaText ? SourcesPane.ParameterValues : null;
            ModelingDraft.SetParameterChoices(choices);
            UpdateContextActions();
            UpdatePortTool();
            var removal = Constructions.SelectedNodeId;
            RemoveConstructionButton.IsEnabled = CanRunModelingAction && (removal.HasValue && SourcesPane.CanRemoveConstruction(removal.Value)
                || SourcesPane.CanRemovePortPlacement(Constructions.SelectedPortRootName));
            UndoModelingButton.IsEnabled = CanMoveHistory(false);
            RedoModelingButton.IsEnabled = CanMoveHistory(true);
        }

        private void UpdateContextActions()
        {
            var source = SolidActionSource();
            var selected = SelectedSolidActionSource();
            bool visible = selected.HasValue && _shownConstructionModel?.ResultSolids.Any(node => node.Id == selected.Value) == true;
            ModelingTools.SetContextActions(
                solid: visible, port: Constructions.SelectedPortName != null,
                shift: CanRunSolidAction(source, LuaPrimitiveSignatures.ShiftOperation),
                rotate: CanRunSolidAction(source, LuaPrimitiveSignatures.RotateOperation),
                clone: CanRunSolidAction(source, LuaPrimitiveSignatures.CloneOperation),
                reverse: CanReverseSelectedPortAxis());
        }

        private void RequestConstructionRemoval(object sender, RoutedEventArgs args)
        {
            if (!CanRunModelingAction)
                return;
            if (Constructions.SelectedPortRootName is string port)
            {
                if (!SourcesPane.TryRemovePortPlacement(port, out string portError))
                {
                    ShowConstructionStatus(portError);
                    return;
                }
                ShowModelingDraft(null);
                RestoreConstructionSelection(null, templateSelected: true);
                return;
            }
            var id = Constructions.SelectedNodeId;
            if (!id.HasValue)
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
            bool isScriptStep = SourcesPane.IsScriptHistoryStep(redo);
            if (!SourcesPane.TryMoveHistory(redo, out var selection, out string error))
            {
                ShowConstructionStatus(error);
                return;
            }

            if (isScriptStep)
            {
                ShowModelingDraft(null);
                var id = selection?.Kind == TemplateSelectionKind.Construction ? SourcesPane.FindConstruction(selection.Value.Name) : null;
                RestoreConstructionSelection(id, templateSelected: !id.HasValue);
                if (selection?.Kind == TemplateSelectionKind.Port)
                    RestorePortHistorySelection(selection.Value);
            }
            else if (selection?.Kind == TemplateSelectionKind.Parameters)
                ParameterLists.RestoreSelection(selection.Value);
            else if (selection?.Kind == TemplateSelectionKind.Port)
            {
                if (ModelingDraft.Draft?.IsPort == true)
                    ShowModelingDraft(null);
                RestorePortHistorySelection(selection.Value);
                UpdateModelingActions();
            }
        }

        private void RestorePortHistorySelection(TemplateSelection selection)
        {
            Ports.RestoreSelection(selection);
            Constructions.RestorePortSelection(selection.Name);
            RefreshPortMarker();
        }

        private void ShowConstructionStatus(string status)
        {
            ConstructionSourceStatus.Text = status;
            ConstructionSourceStatus.Visibility = string.IsNullOrEmpty(status) ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
