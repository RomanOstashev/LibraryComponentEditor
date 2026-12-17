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
            if (draft != null && draft.TargetId != id)
            {
                if (draft.HasChanges && !ConfirmationWindow.Confirm(this, "Несохранённое построение",
                    "Отбросить изменения в параметрах тела и сменить выбор?", "Отбросить"))
                {
                    RestoreConstructionSelection(_selectionBeforeDraft, _templateSelectedBeforeDraft, _pickedSolidBeforeDraft);
                    return;
                }
                ShowModelingDraft(null);
            }

            _pickedSolid = pickedSolid;
            Scene.SelectBody(pickedSolid ?? id);
            if (id.HasValue)
            {
                EditPrimitive(id.Value);
                if (Constructions.SelectedPlacement)
                    ModelingDraft.ShowPlacement();
                else
                    ModelingDraft.ShowBodyParameters();
            }
            UpdateModelingActions();
        }

        private void RestoreConstructionSelection(Guid? id, bool templateSelected = false, Guid? pickedSolid = null)
        {
            _pickedSolid = pickedSolid;
            Constructions.RestoreSelection(id, templateSelected);
            Scene.SelectBody(pickedSolid ?? Constructions.SelectedEditorNodeId);
            UpdateModelingActions();
        }
    }
}
