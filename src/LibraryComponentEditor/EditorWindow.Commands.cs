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
            UpdateBodyBoundsCommand();

            UndoModelingButton.IsEnabled = CanMoveHistory(false);
            RedoModelingButton.IsEnabled = CanMoveHistory(true);
        }

        private void UpdateContextActions()
        {
            var source = SolidActionSource();
            var selected = SelectedSolidActionSource();
            var operands = SelectedBooleanOperands();
            bool visible = selected.HasValue && _shownConstructionModel?.Nodes.Any(node =>
                node.Id == selected.Value && (node.Output == ConstructionTree.ConstructionOutput.Solid || SourcesPane.IsBasisAction(node.Id))) == true;
            bool bodyActionVisible = visible && !SourcesPane.IsBasisAction(selected);
            ModelingTools.SetTangentEdgesAction(bodyActionVisible,
                CanRunSolidAction(source, LuaPrimitiveSignatures.TangentEdgesOperation),
                !selected.HasValue || SourcesPane.GetWorkingBody(selected.Value)?.ShowTangentEdges != false);
            ModelingTools.SetContextActions(
                solid: visible, port: Constructions.SelectedPortName != null,
                shift: CanRunSolidAction(source, LuaPrimitiveSignatures.ShiftOperation),
                rotate: CanRunSolidAction(source, LuaPrimitiveSignatures.RotateOperation),
                clone: CanRunSolidAction(source, LuaPrimitiveSignatures.CloneOperation),
                scale: (bodyActionVisible, CanRunSolidAction(source, LuaPrimitiveSignatures.ScaleOperation)),
                transform: (bodyActionVisible, CanRunSolidAction(source, LuaPrimitiveSignatures.TransformOperation)),
                reverse: CanReverseSelectedPortAxis(),
                subtraction: BooleanActionState(LuaPrimitiveSignatures.SubtractOperation, operands),
                union: BooleanActionState(LuaPrimitiveSignatures.UniteOperation, operands),
                intersection: BooleanActionState(LuaPrimitiveSignatures.IntersectOperation, operands));
        }

        private (bool Visible, bool Enabled) BooleanActionState(string operation, Guid[] operands) =>
            (LuaPrimitiveSignatures.ValidBooleanCount(operation, operands.Length), CanRunBooleanAction(operation, operands));

        private void CollapseConstructions(object sender, RoutedEventArgs args) => Constructions.SetExpansion(false);
        private void ExpandConstructions(object sender, RoutedEventArgs args) => Constructions.SetExpansion(true);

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
                RestoreConstructionSelection(id, clearSelection: !id.HasValue);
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
