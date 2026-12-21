using System;
using System.Linq;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private Guid? _selectionBeforeDraft;
        private Guid? _pickedSolid;
        private Guid? _pickedSolidBeforeDraft;
        private bool _templateSelectedBeforeDraft;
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
            Constructions.RestoreSelection(primitive?.Id, templateSelected: primitive == null);
            ActivateSelection(solid?.Id);
        }

        private void ActivateConstructionSelection() => ActivateSelection(null);

        private void ActivateSelection(Guid? pickedSolid)
        {
            if (_closing || _closed)
                return;

            var id = Constructions.SelectedEditorNodeId;
            var draft = ModelingDraft.Draft;
            string port = Constructions.SelectedPortName;
            if (draft != null && (draft.TargetId != id || draft.PortName != port))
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
            Scene.SelectBody(pickedSolid ?? id);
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
                RestoreConstructionSelection(_selectionBeforeDraft, _templateSelectedBeforeDraft, _pickedSolidBeforeDraft);
            else
            {
                Constructions.RestorePortSelection(_portBeforeDraft);
                RefreshPortMarker();
                UpdateModelingActions();
            }
        }

        private void RestoreConstructionSelection(Guid? id, bool templateSelected = false, Guid? pickedSolid = null)
        {
            _pickedSolid = pickedSolid;
            Constructions.RestoreSelection(id, templateSelected);
            Scene.SelectBody(pickedSolid ?? Constructions.SelectedEditorNodeId);
            RefreshPortMarker();
            UpdateModelingActions();
        }
    }
}
