using System;
using System.Collections.Generic;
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
            ModelingTools.SetContextActions(
                solid: visible, port: Constructions.SelectedPortName != null,
                shift: CanRunSolidAction(source, LuaPrimitiveSignatures.ShiftOperation),
                rotate: CanRunSolidAction(source, LuaPrimitiveSignatures.RotateOperation),
                clone: CanRunSolidAction(source, LuaPrimitiveSignatures.CloneOperation),
                scaleVisible: visible && !SourcesPane.IsBasisAction(selected),
                scale: CanRunSolidAction(source, LuaPrimitiveSignatures.ScaleOperation),
                transform: (visible && !SourcesPane.IsBasisAction(selected), CanRunSolidAction(source, LuaPrimitiveSignatures.TransformOperation)),
                reverse: CanReverseSelectedPortAxis(),
                subtraction: BooleanActionState(LuaPrimitiveSignatures.SubtractOperation, operands),
                union: BooleanActionState(LuaPrimitiveSignatures.UniteOperation, operands),
                intersection: BooleanActionState(LuaPrimitiveSignatures.IntersectOperation, operands));
        }

        private (bool Visible, bool Enabled) BooleanActionState(string operation, Guid[] operands) =>
            (LuaPrimitiveSignatures.ValidBooleanCount(operation, operands.Length), CanRunBooleanAction(operation, operands));

        private (Guid[] Ids, string[] Ports) SelectedRemovalTargets()
        {
            var rows = Constructions.SelectedRows;
            // Grouping rows, argument references and operand links are not independent
            // constructions. Ctrl+A selects them for presentation, not source edits.
            var ids = rows.Where(row => row.Node != null && !row.IsOperandLink &&
                (row.IsConstruction || row.Node.DeclaredParameter != null && row.Icon == "ParameterDeclaration") &&
                !(row.Node.Operation == null && row.Node.Name == "Фрагмент Lua"))
                .Select(row => row.Node.Id).Distinct().ToArray();
            // A selected physical body's own inline actions belong to that body;
            // other bodies (including independent copies) remain separate choices.
            if (_shownConstructionModel != null)
            {
                var roots = new HashSet<Guid>(ids);
                ids = ids.Concat(_shownConstructionModel.Nodes
                    .Where(node => roots.Contains(_shownConstructionModel.SceneRoot(node.Id)))
                    .Select(node => node.Id)).Distinct().ToArray();
            }
            var ports = rows.Where(row => row.PortRootName != null)
                .Select(row => row.PortRootName).Distinct().ToArray();
            return (ids, ports);
        }

        private bool CanRemoveSelectedConstruction
        {
            get
            {
                if (!CanRunModelingAction)
                    return false;
                if (!Constructions.HasMultipleSelection)
                    return Constructions.SelectedNodeId is Guid id && SourcesPane.CanRemoveConstruction(id)
                        || SourcesPane.CanRemovePortPlacement(Constructions.SelectedPortRootName);
                var targets = SelectedRemovalTargets();
                return SourcesPane.CanRemoveConstructions(targets.Ids, targets.Ports);
            }
        }

        private void CollapseConstructions(object sender, RoutedEventArgs args) => Constructions.SetExpansion(false);
        private void ExpandConstructions(object sender, RoutedEventArgs args) => Constructions.SetExpansion(true);

        private void RequestConstructionRemoval(object sender, RoutedEventArgs args)
        {
            if (!CanRemoveSelectedConstruction)
                return;
            if (Constructions.HasMultipleSelection)
            {
                RemoveSelectedConstructions();
                return;
            }
            if (Constructions.SelectedPortRootName is string port)
            {
                if (!SourcesPane.TryRemovePortPlacement(port, out string portError))
                {
                    ShowConstructionStatus(portError);
                    return;
                }
                ShowModelingDraft(null);
                RestoreConstructionSelection(null, clearSelection: true);
                return;
            }
            if (Constructions.SelectedNodeId is Guid id)
                RemoveConstruction(id, cancelOperation: false);
        }

        private void RemoveSelectedConstructions()
        {
            var targets = SelectedRemovalTargets();
            string source = SourcesPane.LuaText;
            var paths = SourcesPane.SavedSourcePaths;
            string parameters = SourcesPane.SavedParameterSnapshot;
            var dependents = SourcesPane.GetBatchRemovalDependents(targets.Ids);
            if (dependents.Length != 0 && !ConfirmationWindow.Confirm(this, "Удаление построения",
                $"Будут также удалены зависимые построения ({dependents.Length}): "
                + string.Join(", ", dependents.Select(name => $"«{name}»")) + ". Продолжить?", "Удалить"))
                return;
            var current = SelectedRemovalTargets();
            if (source != SourcesPane.LuaText || !Nullable.Equals(paths, SourcesPane.SavedSourcePaths)
                || parameters != SourcesPane.SavedParameterSnapshot || !CanRemoveSelectedConstruction
                || !new HashSet<Guid>(targets.Ids).SetEquals(current.Ids) || !new HashSet<string>(targets.Ports).SetEquals(current.Ports))
            {
                ShowConstructionStatus("Исходники или выбор изменились. Повторите команду.");
                return;
            }
            if (!SourcesPane.TryRemoveConstructions(targets.Ids, targets.Ports, out string error))
            {
                ShowConstructionStatus(error);
                return;
            }
            ShowModelingDraft(null);
            RestoreConstructionSelection(null, clearSelection: true);
        }

        private bool CanCancelBoolean(Guid id) => CanRunModelingAction && !SourcesPane.HasUnsavedLua &&
            _shownConstructionModel?.Nodes.Any(node => node.Id == id && LuaPrimitiveSignatures.IsBoolean(node.Operation)) == true &&
            SourcesPane.CanRemoveConstruction(id);

        private Action CaptureBooleanCancellation(Guid id)
        {
            if (!CanCancelBoolean(id))
                return null;

            string source = SourcesPane.LuaText;
            var paths = SourcesPane.SavedSourcePaths;
            return () =>
            {
                // A harmless reparse recreates rows but retains the operation's ID.
                // A different source, template or newly blocked action is not the same command.
                if (SourcesPane.LuaText != source || !Nullable.Equals(SourcesPane.SavedSourcePaths, paths)
                    || !CanCancelBoolean(id))
                {
                    ShowConstructionStatus("Исходники или состояние операции изменились. Откройте меню заново.");
                    return;
                }
                RemoveConstruction(id, cancelOperation: true);
            };
        }

        private void RemoveConstruction(Guid id, bool cancelOperation)
        {
            string source = SourcesPane.LuaText;
            var dependents = SourcesPane.GetRemovalDependents(id);
            bool cascade = dependents.Length > 0;
            string title = cancelOperation ? "Отмена операции" : "Удаление построения";
            string action = cancelOperation ? "Отменить" : "Удалить";
            string target = cancelOperation ? "отмене выбранной операции" : "удалении выбранного построения";
            if (cascade && !ConfirmationWindow.Confirm(this, title,
                $"При {target} будут также удалены зависимые построения ({dependents.Length}): "
                + string.Join(", ", dependents.Select(name => $"«{name}»")) + ". Продолжить?", action))
                return;
            // Do not extend the confirmed cascade if the model changed while the dialog was open.
            if (source != SourcesPane.LuaText || !CanRunModelingAction || !SourcesPane.CanRemoveConstruction(id))
            {
                ShowConstructionStatus("Исходники изменились. Проверьте построение и повторите команду.");
                return;
            }
            if (!SourcesPane.TryRemoveConstruction(id, out string error, cascade))
            {
                ShowConstructionStatus(error);
                return;
            }

            ShowModelingDraft(null);
            RestoreConstructionSelection(null, clearSelection: true);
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
