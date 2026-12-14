using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ModelingWorkspace;
using LibraryComponentEditor.ParametersJson;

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
                OpenModelingDraft(BoxPreview.CreateDraft(SourcesPane.LuaText, id, block.Values, block.ReadOnly, block.Bindable, block.BoundParameters, block.Formulas));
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

        private void BindBlockParameter(int index, StyleParameterOption parameter)
        {
            var draft = ModelingDraft.Draft;
            if (draft == null || index < 0 || index >= draft.Fields.Count)
                return;
            if (!(draft.TargetId is Guid id))
            {
                ModelingDraft.ChooseDraftParameter(index, parameter);
                return;
            }

            if (SourcesPane.HasUnsavedLua)
            {
                ModelingDraft.ShowError("Сохраните или отмените правки Lua перед привязкой параметра.");
                return;
            }

            var block = SourcesPane.GetEditableBlock(id);
            if (block.Values == null || draft.SourceText != SourcesPane.LuaText || !block.Bindable[index])
            {
                ModelingDraft.ShowError("Lua изменился. Откройте карточку построения заново.");
                return;
            }

            block.Values[index] = parameter.Value;
            if (BoxPreview.Build(block.Values) == null)
            {
                ModelingDraft.ShowError("Габариты выходят за допустимый диапазон.");
                return;
            }

            var bindings = new StyleParameterOption[block.Values.Length];
            bindings[index] = parameter;
            if (!SourcesPane.TryApplyBlock(draft.SourceText, id, block.Values, bindings, out var resultId, out var error))
            {
                ModelingDraft.ShowError(error);
                return;
            }

            ReloadBoundDraft(draft, resultId.Value, index);
        }

        private void ApplyModelingDraft()
        {
            var draft = ModelingDraft.Draft;
            if (draft == null || (draft.TargetId.HasValue && !draft.HasChanges))
                return;

            if (BuildDraftPreview(draft, out var values, out var error) == null)
            {
                ModelingDraft.ShowError(error);
                return;
            }

            if (!SourcesPane.TryApplyBlock(draft.SourceText, draft.TargetId, values, draft.ParameterBindings, out var id, out error, draft.Formulas))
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
            var preview = draft == null ? null : BuildDraftPreview(draft, out _, out error);
            if (draft?.TargetId is Guid id && draft.SourceText == SourcesPane.LuaText
                && draft.Fields.Any(field => field.IsReadOnly) && !SourcesPane.HasResolvedBlock(id))
            {
                preview = null;
                error = "Проверьте связанные параметры построения.";
            }
            Scene.ShowDraft(SourcesPane.TrialActive ? null : preview);
            ModelingDraft.SetCanApply(preview != null && (!draft.TargetId.HasValue || draft.HasChanges));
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
                if (draft?.TargetId is Guid target && !draft.HasChanges && draft.SourceText != SourcesPane.LuaText)
                {
                    var block = SourcesPane.GetEditableBlock(target);
                    if (block.Values != null)
                        ReloadBoundDraft(draft, target, -1);
                }
                else if (draft != null && draft.SourceText == SourcesPane.LuaText
                    && draft.Fields.Any(field => field.IsReadOnly))
                {
                    var block = draft.TargetId is Guid id ? SourcesPane.GetEditableBlock(id) : default;
                    ModelingDraft.RefreshReadOnlyValues(SourcesPane.ParameterValues, block.Values, block.BoundParameters);
                }
            }

            RefreshTrialOptions();
            ShowConstructionStatus(status);
            UpdateModelingActions();
        }

        private void RefreshAcceptedGeometry()
        {
            var editingId = ModelingDraft.Draft?.TargetId;
            Scene.ShowAccepted(SourcesPane.ResultBlocks.Where(block => SourcesPane.TrialActive || block.Key != editingId)
                .Select(block => new KeyValuePair<Guid, MeshGeometry3D>(block.Key, BoxPreview.Build(block.Value))));
        }
    }
}
