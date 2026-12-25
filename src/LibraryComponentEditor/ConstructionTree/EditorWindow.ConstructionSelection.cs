using System;
using System.Linq;
using System.Collections.Generic;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private Guid? _pickedSolid;
        private bool _restoringBooleanSelection;
        private (Guid? Node, Guid? PickedSolid, bool NoSelection, string Port) _selectionBeforeDraft;
        private bool HasDraftChanges => ModelingDraft.Draft?.HasChanges == true || ModelingDraft.HasPendingDeferredInput;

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
                if (solid == null)
                    return;
                var chain = new HashSet<Guid>(model.SceneSelectionChain(solid).Select(node => node.Id));
                Constructions.ToggleSceneRows(primitive.Id, null,
                    row => row.SceneSelectionNodeId is Guid nodeId && chain.Contains(nodeId));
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

        private void ReconcileSelectionAfterModelRefresh(bool wasMultiple)
        {
            // Rebuilding rows silently restores surviving selections. If only one remains, reopen its editor
            // just as when Ctrl-click reduces a multiple selection to one row.
            if (wasMultiple && !Constructions.HasMultipleSelection && !Constructions.HasNoSelection && ModelingDraft.Draft == null)
                ActivateConstructionSelection();
        }

        private void ActivateSelection(Guid? pickedSolid)
        {
            if (_closing || _closed || _restoringBooleanSelection)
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
            if (ModelingDraft.Draft?.IsBoolean == true && !ModelingDraft.Draft.TargetId.HasValue)
            {
                _restoringBooleanSelection = true;
                try
                {
                    Constructions.SelectSceneRows(ModelingDraft.Draft.BooleanChoices.Select(choice => choice.Id), Array.Empty<string>());
                    RefreshSceneSelection();
                    UpdateModelingActions();
                }
                finally { _restoringBooleanSelection = false; }
                return;
            }
            if (_selectionBeforeDraft.Port == null)
                RestoreConstructionSelection(_selectionBeforeDraft.Node, _selectionBeforeDraft.NoSelection, _selectionBeforeDraft.PickedSolid);
            else
            {
                Constructions.RestorePortSelection(_selectionBeforeDraft.Port);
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
        private IEnumerable<Guid> SelectedSceneBodies(ISet<Guid> selected = null)
        {
            if (_shownConstructionModel == null)
                return Array.Empty<Guid>();
            if (!Constructions.HasMultipleSelection && _pickedSolid.HasValue)
                return new[] { _pickedSolid.Value };
            selected = selected ?? SelectedBodyTerminals();
            return _shownConstructionModel.ResultSolids.Where(node => selected.Contains(node.Id)).Select(node => node.Id);
        }

        private void RefreshSceneSelection()
        {
            var selected = SelectedBodyTerminals();
            Scene.SelectBodies(SelectedSceneBodies(selected));
            RefreshOperandSelection(selected);
            if (ModelingDraft.Draft == null)
                RefreshSelectedLocalBases();
        }

        private void RefreshSelectedLocalBases()
        {
            // Auxiliary bases are not scene bodies, but a tree multi-selection
            // still has to display every selected construction.
            var ids = Constructions.SelectedRows.Select(row => row.SceneSelectionNodeId)
                .Where(id => id.HasValue).Select(id => id.Value).Distinct();
            var bases = SourcesPane.TrialActive || SourcesPane.VisualizationDiagnostic != null || _shownConstructionModel == null
                ? Enumerable.Empty<double[]>()
                : ids.Where(id => _shownConstructionModel.Nodes.Any(node => node.Id == id &&
                        node.Operation == LuaPrimitiveSignatures.PlacementOperation))
                    .Select(id => SourcesPane.GetEditablePrimitive(id).Values);
            Scene.ShowLocalBases(bases);
        }
    }
}
