using System;
using System.Linq;
using System.Collections.Generic;
using LibraryComponentEditor.ConstructionTree;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private Guid? _selectionBeforeDraft;
        private Guid? _pickedSolid;
        private Guid? _pickedSolidBeforeDraft;
        private bool _noSelectionBeforeDraft;
        private string _portBeforeDraft;
        private bool HasDraftChanges => ModelingDraft.Draft?.HasChanges == true || ModelingDraft.HasPendingPortInput;

        private void SelectModelingTab(Guid id, bool placement)
        {
            Constructions.RestoreSelection(id);
            ActivateConstructionSelection();
            if (placement && ModelingDraft.Draft?.TargetId == id)
                ModelingDraft.ShowPlacement();
        }

        private void SelectSceneBody(Guid? id)
        {
            var model = _shownConstructionModel;
            var solid = id.HasValue ? model?.Nodes.FirstOrDefault(node => node.Id == id) : null;
            var primitive = solid == null ? null : model.GetSceneSelectionRoot(solid);
            if (Scene.AdditiveSelection)
            {
                Constructions.ChooseSceneRow(primitive?.Id, null, additive: true);
                return;
            }
            Constructions.RestoreSelection(primitive?.Id, clearSelection: primitive == null);
            ActivateSelection(solid?.Id);
        }

        private void ToggleSceneDraftSelection()
        {
            // A saved body being edited is rendered in the draft layer, not among accepted hits.
            if (ModelingDraft.Draft?.TargetId is Guid target && Constructions.SelectedEditorNodeId == target
                && Constructions.SelectedRows.Count == 1)
                Constructions.ChooseRows(Constructions.SelectedRows.Single(), System.Windows.Input.ModifierKeys.Control);
        }

        private void ActivateConstructionSelection() => ActivateSelection(null);

        private void ActivateSelection(Guid? pickedSolid)
        {
            if (_closing || _closed)
                return;

            var id = Constructions.SelectedEditorNodeId;
            var draft = ModelingDraft.Draft;
            string port = Constructions.SelectedPortName;
            if (draft != null && (Constructions.HasMultipleSelection || draft.TargetId != id || draft.PortName != port))
            {
                if (HasDraftChanges && !TrySavePortBeforeChangingSelection(draft) && !ConfirmationWindow.Confirm(this, "Несохранённое построение",
                    "Отбросить изменения и сменить выбор?", "Отбросить"))
                {
                    RestoreSelectionBeforeDraft();
                    return;
                }
                ShowModelingDraft(null);
            }

            _pickedSolid = pickedSolid;
            RefreshSceneSelection();
            if (port != null)
            {
                if (ModelingDraft.Draft == null)
                    OpenPortDraft(port);
            }
            else if (id.HasValue)
            {
                EditPrimitive(id.Value);
                if (Constructions.SelectedPlacement)
                    ModelingDraft.ShowPlacement();
                else
                    ModelingDraft.ShowBodyParameters();
            }
            RefreshPortMarker();
            UpdateModelingActions();
        }

        private void RestoreSelectionBeforeDraft()
        {
            if (_portBeforeDraft == null)
                RestoreConstructionSelection(_selectionBeforeDraft, _noSelectionBeforeDraft, _pickedSolidBeforeDraft);
            else
            {
                Constructions.RestorePortSelection(_portBeforeDraft);
                RefreshPortMarker();
                UpdateModelingActions();
            }
        }

        private void RestoreConstructionSelection(Guid? id, bool clearSelection = false, Guid? pickedSolid = null)
        {
            _pickedSolid = pickedSolid;
            Constructions.RestoreSelection(id, clearSelection);
            RefreshSceneSelection();
            RefreshPortMarker();
            UpdateModelingActions();
        }
        private IEnumerable<Guid> SelectedSceneBodies()
        {
            if (_shownConstructionModel == null)
                return Array.Empty<Guid>();
            if (!Constructions.HasMultipleSelection && _pickedSolid.HasValue)
                return new[] { _pickedSolid.Value };
            var ids = new HashSet<Guid>(Constructions.SelectedRows.Select(row => row.EditorTargetId ?? row.Node?.Id)
                .Where(id => id.HasValue).Select(id => id.Value));
            return _shownConstructionModel.ResultSolids.Where(node => MatchesSelectedBody(node, ids)).Select(node => node.Id);
        }

        private bool MatchesSelectedBody(ConstructionNode node, HashSet<Guid> selected)
        {
            // A chain of transformations represents the same physical body. Clones remain distinct.
            while (true)
            {
                if (selected.Contains(node.Id))
                    return true;
                if (!ConstructionTree.Lua.LuaPrimitiveSignatures.IsTransform(node.Operation))
                    return false;
                node = _shownConstructionModel.GetNode(node.Inputs[0].NodeId);
            }
        }

        private void RefreshSceneSelection() => Scene.SelectBodies(SelectedSceneBodies());

    }
}
