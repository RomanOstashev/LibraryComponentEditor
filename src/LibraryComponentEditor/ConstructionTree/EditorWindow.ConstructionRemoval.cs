using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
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
                FinishConstructionRemoval();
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
                $"Удаление затронет зависимые построения ({dependents.Length}): "
                + string.Join(", ", dependents.Select(name => $"«{name}»")) + ". Удалить выбранные и зависимые построения?", "Удалить", confirmOnEnter: true))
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
            FinishConstructionRemoval();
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
                + string.Join(", ", dependents.Select(name => $"«{name}»")) + ". Подтвердить действие?", action, confirmOnEnter: !cancelOperation))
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

            FinishConstructionRemoval();
        }

        private void FinishConstructionRemoval()
        {
            ShowModelingDraft(null);
            RestoreConstructionSelection(null, clearSelection: true);
        }
    }
}
