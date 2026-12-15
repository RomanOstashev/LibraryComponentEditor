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

        private void ShowPrimitiveDraft(string operation)
        {
            var current = ModelingDraft.Draft;
            if (current?.Operation == operation && !current.TargetId.HasValue)
            {
                CancelModelingDraft();
                return;
            }

            if (current?.HasChanges == true && !ConfirmationWindow.Confirm(this, "Несохранённое построение",
                "Отбросить изменения в параметрах тела и выбрать другой инструмент?", "Отбросить"))
                return;

            OpenModelingDraft(PrimitivePreview.CreateDraft(SourcesPane.LuaText, operation));
        }

        private void EditPrimitive(Guid id)
        {
            if (ModelingDraft.Draft != null)
                return;
            var block = SourcesPane.GetEditablePrimitive(id);
            if (block.Values != null)
                OpenModelingDraft(PrimitivePreview.CreateDraft(SourcesPane.LuaText, block.Operation, id, block.Values, block.ReadOnly, block.Bindable, block.BoundParameters, block.Formulas, block.InputId));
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
                EditPrimitive(id.Value);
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

        private string BindPrimitiveParameter(int index, StyleParameterOption parameter)
        {
            var draft = ModelingDraft.Draft;
            if (!(draft.TargetId is Guid id))
            {
                if (!draft.Fields[index].AcceptsValue(parameter.Value))
                    return "Выберите параметр с положительным значением для габарита.";
                ModelingDraft.ChooseDraftParameter(index, parameter);
                return null;
            }

            if (SourcesPane.HasUnsavedLua)
                return "Сохраните или отмените правки Lua перед привязкой параметра.";

            var block = SourcesPane.GetEditablePrimitive(id);
            if (block.Values == null || draft.SourceText != SourcesPane.LuaText || !block.Bindable[index])
                return "Lua изменился. Откройте карточку построения заново.";

            block.Values[index] = parameter.Value;
            if (PreviewGeometry(draft, block.Values) == null)
                return "Габариты выходят за допустимый диапазон.";

            var bindings = new StyleParameterOption[block.Values.Length];
            bindings[index] = parameter;
            if (!SourcesPane.TryApplyPrimitive(draft.SourceText, draft.Operation, id, block.Values, bindings, out var resultId, out var error))
                return error;

            ReloadBoundDraft(draft, resultId.Value, index);
            return null;
        }

        private void ApplyModelingDraft()
        {
            if (!ModelingDraft.FinishInlineInput())
                return;

            var draft = ModelingDraft.Draft;
            if (draft == null || (draft.TargetId.HasValue && !draft.HasChanges))
                return;

            if (!TryCommitDraft(draft, out string error))
                ModelingDraft.ShowError(error);
        }

        private bool TryCommitDraft(ConstructionDraft draft, out string error, Point3D? origin = null)
        {
            if (BuildDraftPreview(draft, out var values, out error, origin) == null
                || !SourcesPane.TryApplyPrimitive(draft.SourceText, draft.Operation, draft.TargetId,
                    values, draft.ParameterBindings, out var id, out error, draft.Formulas, draft.InputId))
                return false;

            ShowModelingDraft(null);
            RestoreConstructionSelection(id);
            return true;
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
            var previous = ModelingDraft.Draft;
            var previousTarget = previous?.TargetId;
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
            Scene.SetWorkPlanePicking(false);
            ModelingDraft.ShowDraft(draft);
            if (previousTarget != draft?.TargetId || previous?.InputId != draft?.InputId)
                RefreshAcceptedGeometry();
        }

        private void UpdateDraftPreview()
        {
            string error = "";
            var draft = ModelingDraft.Draft;
            var preview = draft == null ? null : BuildDraftPreview(draft, out _, out error);
            if (draft?.TargetId is Guid id && draft.SourceText == SourcesPane.LuaText
                && draft.Fields.Any(field => field.IsReadOnly) && !SourcesPane.HasResolvedPrimitive(id))
            {
                preview = null;
                error = "Проверьте связанные параметры построения.";
            }
            Scene.ShowDraft(SourcesPane.TrialActive && draft?.TargetId.HasValue == true ? null : preview);
            ModelingDraft.SetCanPickPoint(CanPickWorkPlanePoint(draft));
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
                    var block = SourcesPane.GetEditablePrimitive(target);
                    if (block.Values != null)
                        ReloadBoundDraft(draft, target, -1);
                }
                else if (draft != null && draft.SourceText == SourcesPane.LuaText
                    && draft.Fields.Any(field => field.IsReadOnly))
                {
                    var block = draft.TargetId is Guid id ? SourcesPane.GetEditablePrimitive(id) : default;
                    ModelingDraft.RefreshReadOnlyValues(SourcesPane.ParameterValues, block.Values, block.BoundParameters, block.Formulas);
                }
            }

            RefreshTrialOptions();
            ShowConstructionStatus(status);
            UpdateModelingActions();
        }

        private void RefreshAcceptedGeometry()
        {
            var editingId = ModelingDraft.Draft?.TargetId;
            var draft = ModelingDraft.Draft;
            Guid? beingTransformed = draft?.TargetId == null ? draft?.InputId : null;
            Scene.ShowAccepted(SourcesPane.ResultBodies.Where(body => (SourcesPane.TrialActive || body.Id != editingId)
                    && body.Id != beingTransformed)
                .Select(body => new KeyValuePair<Guid, PrimitivePreview>(body.Id, PrimitivePreview.FromRecipe(body.Shape))));
        }
    }
}
