using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ModelingWorkspace;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private const double DraftPaneMinimumHeight = 150;
        private ConstructionModel _shownConstructionModel;
        private Guid? _selectionBeforeDraft;
        private Guid? _pickedSolid;
        private Guid? _pickedSolidBeforeDraft;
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
            var node = _shownConstructionModel?.Nodes.FirstOrDefault(candidate => candidate.Id == id);
            if (node?.Operation == LuaPrimitiveSignatures.CloneOperation)
            {
                OpenModelingDraft(PrimitivePreview.CreateDraft(SourcesPane.LuaText, node.Operation, id));
                return;
            }

            var block = SourcesPane.GetEditablePrimitive(id);
            if (block.Values != null)
                OpenModelingDraft(PrimitivePreview.CreateDraft(SourcesPane.LuaText, block.Operation, id, block.Values, block.ReadOnly, block.Bindable, block.BoundParameters, block.Formulas, block.InputId));
        }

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

        private void OpenModelingDraft(ConstructionDraft draft)
        {
            _selectionBeforeDraft = Constructions.SelectedEditorNodeId;
            _pickedSolidBeforeDraft = _pickedSolid;
            _templateSelectedBeforeDraft = Constructions.IsTemplateSelected;
            ShowModelingDraft(draft);
        }

        private string BindPrimitiveParameter(int index, StyleParameterOption parameter)
        {
            var draft = ModelingDraft.Draft;
            if (!draft.Fields[index].AcceptsUnit(parameter))
                return "Единица измерения параметра не подходит для этого поля. В формуле можно использовать отношение величин с одинаковыми единицами.";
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

        private void ApplyPrimitiveEdit()
        {
            var draft = ModelingDraft.Draft;
            if (draft?.TargetId.HasValue == true && !draft.IsTransform && !draft.IsClone && draft.HasChanges)
                ApplyModelingDraft(keepEditor: true);
        }

        private void ApplyModelingDraft() => ApplyModelingDraft(keepEditor: false);

        private void ApplyModelingDraft(bool keepEditor)
        {
            if (!ModelingDraft.FinishInlineInput())
                return;

            var draft = ModelingDraft.Draft;
            if (draft == null || (draft.TargetId.HasValue && !draft.HasChanges))
                return;

            if (!TryCommitDraft(draft, out string error, keepEditor: keepEditor))
                ModelingDraft.ShowError(error);
        }

        private bool TryCommitDraft(ConstructionDraft draft, out string error, Point3D? origin = null, bool keepEditor = false)
        {
            if (BuildDraftPreview(draft, out var values, out error, origin) == null
                || !SourcesPane.TryApplyPrimitive(draft.SourceText, draft.Operation, draft.TargetId,
                    values, draft.ParameterBindings, out var id, out error, draft.Formulas, draft.InputId, forcePlacement: origin.HasValue))
                return false;

            if (keepEditor && draft.TargetId.HasValue && !draft.IsTransform)
                ReloadBoundDraft(draft, id.Value, -1, draft.Fields.Count + 1);
            else
            {
                ShowModelingDraft(null);
                RestoreConstructionSelection(id);
                if (draft.IsTransform && id.HasValue)
                    EditPrimitive(id.Value);
            }
            return true;
        }

        private void CancelModelingDraft()
        {
            if (ModelingDraft.Draft == null)
                return;
            var draft = ModelingDraft.Draft;
            ShowModelingDraft(null);
            RestoreConstructionSelection(_selectionBeforeDraft, _templateSelectedBeforeDraft, _pickedSolidBeforeDraft);
            if (draft.IsTransform && _selectionBeforeDraft is Guid id)
                EditPrimitive(id);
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
            var selected = draft?.TargetId ?? draft?.InputId;
            var model = _shownConstructionModel;
            var owner = selected.HasValue ? model?.Nodes.FirstOrDefault(node => node.Id == selected) : null;
            var root = owner == null ? null : model.GetActionRoot(owner);
            bool placementSelected = previous?.TargetId == draft?.TargetId && ModelingDraft.IsPlacementSelected;
            ModelingDraft.ShowDraft(draft, root?.Id, root?.HasPlacement == true,
                root == null ? Array.Empty<ConstructionNode>() : model.GetActions(root.Id).ToArray(), placementSelected);
            if (previousTarget != draft?.TargetId || previous?.InputId != draft?.InputId)
                RefreshAcceptedGeometry();
        }

        private void UpdateDraftPreview()
        {
            string error = "";
            var draft = ModelingDraft.Draft;
            double[] values = null;
            var preview = draft == null || draft.IsClone ? null : BuildDraftPreview(draft, out values, out error);
            if (draft?.TargetId is Guid id && draft.SourceText == SourcesPane.LuaText
                && draft.Fields.Any(field => field.IsReadOnly) && !SourcesPane.HasResolvedPrimitive(id))
            {
                preview = null;
                error = "Проверьте связанные параметры построения.";
            }
            bool hidden = draft?.TargetId is Guid target && (SourcesPane.TrialActive
                || !draft.HasChanges && _shownConstructionModel?.GetRole(target) == ConstructionRole.Operand);
            Scene.ShowDraft(hidden ? null : preview);
            Scene.ShowRotationAxis(!hidden && preview != null && ModelingDraft.ShowsCustomAxis ? values : null);
            ModelingDraft.SetCanPickPoint(CanPickWorkPlanePoint(draft));
            ModelingDraft.SetCanApply(preview != null && (!draft.TargetId.HasValue || draft.HasChanges));
            ModelingDraft.ShowError(draft?.IsClone == true ? "Копия создаётся на месте оригинала. Выберите «Переместить», чтобы разнести тела." : error);
            UpdateModelingActions();
        }

        private void ShowConstructionModel(ConstructionModel model, string status)
        {
            if (!ReferenceEquals(model, _shownConstructionModel))
            {
                _shownConstructionModel = model;
                if (_pickedSolid.HasValue && !model.ResultSolids.Any(node => node.Id == _pickedSolid))
                    _pickedSolid = null;
                Constructions.ShowModel(model);
                RefreshAcceptedGeometry();
                Scene.SelectBody(_pickedSolid ?? Constructions.SelectedEditorNodeId);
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
            Scene.ShowAccepted(SourcesPane.ResultBodies.Where(body => (SourcesPane.TrialActive || draft?.IsClone == true || body.Id != editingId)
                    && body.Id != beingTransformed)
                .Select(body => new KeyValuePair<Guid, PrimitivePreview>(body.Id, PrimitivePreview.FromRecipe(body.Shape))));
        }
    }
}
