using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private const double DraftPaneMinimumHeight = 150;
        private ConstructionModel _shownConstructionModel;
        private Guid? _selectionBeforeDraft;
        private bool _templateSelectedBeforeDraft;
        private GridLength _draftRowHeight = new GridLength(1, GridUnitType.Star);

        private void ShowBlockDraft()
        {
            if (ModelingDraft.Draft == null)
                OpenModelingDraft(BoxPreview.CreateDraft(SourcesPane.LuaText));
            else
                CancelModelingDraft();
        }

        private void EditBlock(Guid id)
        {
            if (ModelingDraft.Draft != null)
                return;
            var block = SourcesPane.GetEditableBlock(id);
            if (block.Values != null)
                OpenModelingDraft(BoxPreview.CreateDraft(SourcesPane.LuaText, id, block.Values, block.ReadOnly, block.Bindable));
        }

        private void SelectSceneBody(Guid? id)
        {
            Constructions.RestoreSelection(id, templateSelected: !id.HasValue);
            ActivateConstructionSelection();
        }

        private void ActivateConstructionSelection()
        {
            if (_closing || _closed)
                return;

            var id = Constructions.SelectedNodeId;
            var draft = ModelingDraft.Draft;
            if (draft != null)
            {
                if (draft.TargetId == id)
                    return;
                if (draft.HasChanges && !ConfirmationWindow.Confirm(this, "Несохранённое построение",
                    "Отбросить изменения в параметрах тела и сменить выбор?", "Отбросить"))
                {
                    RestoreConstructionSelection(_selectionBeforeDraft, _templateSelectedBeforeDraft);
                    return;
                }
                ShowModelingDraft(null);
            }
            Scene.SelectBody(id);
            if (id.HasValue)
                EditBlock(id.Value);
            UpdateModelingActions();
        }

        private void RestoreConstructionSelection(Guid? id, bool templateSelected = false)
        {
            Constructions.RestoreSelection(id, templateSelected);
            Scene.SelectBody(Constructions.SelectedNodeId);
            UpdateModelingActions();
        }

        private void OpenModelingDraft(ConstructionDraft draft)
        {
            _selectionBeforeDraft = Constructions.SelectedNodeId;
            _templateSelectedBeforeDraft = Constructions.IsTemplateSelected;
            ShowModelingDraft(draft);
        }

        private void ApplyModelingDraft()
        {
            var draft = ModelingDraft.Draft;
            if (draft == null)
                return;

            if (draft.BuildPreview(SourcesPane.ParameterValues, out var values, out var error) == null)
            {
                ModelingDraft.ShowError(error);
                return;
            }

            if (!SourcesPane.TryApplyBlock(draft.SourceText, draft.TargetId, values, draft.ParameterBindings, out var id, out error))
            {
                ModelingDraft.ShowError(error);
                return;
            }

            ShowModelingDraft(null);
            RestoreConstructionSelection(id);
        }

        private void CancelModelingDraft()
        {
            if (ModelingDraft.Draft == null)
                return;
            ShowModelingDraft(null);
            RestoreConstructionSelection(_selectionBeforeDraft, _templateSelectedBeforeDraft);
        }

        private void ShowModelingDraft(ConstructionDraft draft)
        {
            var previousTarget = ModelingDraft.Draft?.TargetId;
            bool wasOpen = ModelingDraft.Draft != null;
            bool open = draft != null;
            if (open != wasOpen)
            {
                if (open)
                {
                    ModelingDraftRow.Height = _draftRowHeight;
                    ModelingDraftRow.MinHeight = DraftPaneMinimumHeight;
                }
                else
                {
                    _draftRowHeight = ModelingDraftRow.Height;
                    ModelingDraftRow.MinHeight = 0;
                    ModelingDraftRow.Height = new GridLength(0);
                }
                ModelingDraftSplitter.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            }
            ModelingDraft.ShowDraft(draft);
            if (previousTarget != draft?.TargetId)
                RefreshAcceptedGeometry();
        }

        private void UpdateDraftPreview()
        {
            string error = "";
            var draft = ModelingDraft.Draft;
            var preview = draft?.BuildPreview(SourcesPane.ParameterValues, out error);
            if (draft?.TargetId is Guid id && draft.SourceText == SourcesPane.LuaText
                && draft.Fields.Any(field => field.IsReadOnly) && !SourcesPane.HasResolvedBlock(id))
            {
                preview = null;
                error = "Проверьте связанные параметры построения.";
            }
            Scene.ShowDraft(preview);
            ModelingDraft.SetCanApply(preview != null);
            ModelingDraft.ShowError(error);
            UpdateModelingActions();
        }

        private void ShowConstructionModel(ConstructionModel model, string status)
        {
            if (!ReferenceEquals(model, _shownConstructionModel))
            {
                _shownConstructionModel = model;
                Constructions.ShowModel(model);
                RefreshAcceptedGeometry();
                Scene.SelectBody(Constructions.SelectedNodeId);
                var draft = ModelingDraft.Draft;
                if (draft != null && draft.SourceText == SourcesPane.LuaText
                    && draft.Fields.Any(field => field.IsReadOnly))
                {
                    var values = draft.TargetId is Guid id ? SourcesPane.GetEditableBlock(id).Values : null;
                    ModelingDraft.RefreshReadOnlyValues(SourcesPane.ParameterValues, values);
                }
            }

            ShowConstructionStatus(status);
            UpdateModelingActions();
        }

        private void RefreshAcceptedGeometry()
        {
            var editingId = ModelingDraft.Draft?.TargetId;
            Scene.ShowAccepted(SourcesPane.ResultBlocks.Where(block => block.Key != editingId)
                .Select(block => new KeyValuePair<Guid, MeshGeometry3D>(block.Key, BoxPreview.Build(block.Value))));
        }
    }
}
