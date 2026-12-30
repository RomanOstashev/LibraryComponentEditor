using System;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private const double DraftPaneMinimumHeight = 150;
        private GridLength _draftRowHeight = new GridLength(1, GridUnitType.Star);

        private void ShowPrimitiveDraft(string operation)
        {
            var current = ModelingDraft.Draft;
            if (current != null && !current.TargetId.HasValue && LuaPrimitiveSignatures.SameConstructionKind(current.Operation, operation))
            {
                CancelModelingDraft();
                return;
            }

            if (HasDraftChanges && !ConfirmationWindow.Confirm(this, "Несохранённое построение",
                "Отбросить несохранённые изменения построения и выбрать другой инструмент?", "Отбросить"))
                return;

            if (Constructions.HasMultipleSelection)
                RestoreConstructionSelection(null, clearSelection: true);
            double[] initial = operation == LuaPrimitiveSignatures.PlacementOperation
                ? new double[3].Concat(PlacementBasis.DirectionsForPreset(ModelingDraft.LastBasisPreset)).ToArray()
                : null;
            OpenModelingDraft(ConstructionDraftFactory.Create(SourcesPane.LuaText, operation, initial: initial));
            if (ModelingDraft.Draft?.IsPlacementBasis == true)
                StartBasisPointPicking();
        }

        private void EditPrimitive(Guid id)
        {
            if (ModelingDraft.Draft != null)
                return;
            var node = _shownConstructionModel?.Nodes.FirstOrDefault(candidate => candidate.Id == id);
            if (node?.Operation == LuaPrimitiveSignatures.SubtractOperation)
            {
                var draft = CreateSavedSubtraction(id);
                if (draft != null)
                    OpenModelingDraft(draft);
                return;
            }
            if (node?.Operation == LuaPrimitiveSignatures.CloneOperation)
            {
                OpenModelingDraft(ConstructionDraftFactory.Create(SourcesPane.LuaText, node.Operation, id));
                return;
            }

            var block = SourcesPane.GetEditablePrimitive(id);
            if (block.Values != null)
                OpenModelingDraft(ConstructionDraftFactory.FromEditable(SourcesPane.LuaText, id, block));
        }

        private ConstructionDraft CreateSavedSubtraction(Guid target)
        {
            var node = _shownConstructionModel?.Nodes.FirstOrDefault(candidate => candidate.Id == target);
            if (node?.Operation != LuaPrimitiveSignatures.SubtractOperation)
                return null;
            var choices = SourcesPane.SubtractionChoices(target);
            var operands = node.Inputs.Select(input => input.NodeId).ToArray();
            if (operands.Length != 2 || !operands.All(choices.Contains))
                return null;
            return ConstructionDraft.ForBoolean(SourcesPane.LuaText, node.Operation,
                choices.Select(id => (id, _shownConstructionModel.GetNode(id).Name)).ToArray(),
                SourcesPane.SavedParameterSnapshot, target, operands);
        }

        private bool TryConfirmDraftByClick()
        {
            var draft = ModelingDraft.Draft;
            bool confirm = draft?.ConfirmsBySceneClick == true && (draft.IsBoolean ? draft.HasChanges
                : !draft.TargetId.HasValue || HasDraftChanges);
            if (!confirm)
                return false;
            // Keep the draft and its selection if validation fails; the click has still been
            // processed as a modeling confirmation, not a selection change.
            ApplyModelingDraft();
            return true;
        }

        private bool ConfirmDeferredDraftDiscard()
        {
            var draft = ModelingDraft.Draft;
            if (draft?.RequiresDeferredDiscardConfirmation != true || !HasDraftChanges)
                return true;
            if (draft?.IsPort == true)
                return ConfirmationWindow.Confirm(this, "Несохранённое размещение",
                    "Отбросить изменения в параметрах порта?", "Отбросить");
            return ConfirmationWindow.Confirm(this, "Несохранённое построение",
                draft.IsPrism ? "Отбросить изменения в параметрах призмы?" : draft.IsScale ? "Отбросить изменения масштаба тела?"
                : draft.IsNamedTransform ? "Отбросить изменения преобразования тела по системе координат?"
                : "Отбросить изменения локальной системы координат?", "Отбросить");
        }

        private void OpenModelingDraft(ConstructionDraft draft)
        {
            _selectionBeforeDraft = (Constructions.SelectedEditorNodeId, _pickedSolid,
                Constructions.HasNoSelection, Constructions.SelectedPortName);
            ShowModelingDraft(draft);
        }

        private void ApplyPrimitiveEdit()
        {
            var draft = ModelingDraft.Draft;
            if (draft?.TargetId.HasValue == true && !draft.IsTransform && !draft.IsClone && !draft.IsBoolean && !draft.UsesDeferredEdits && draft.HasChanges)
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
            if (draft.IsPort)
            {
                ApplyPortDraft(draft);
                return;
            }

            if (!TryCommitDraft(draft, out string error, keepEditor: keepEditor))
                ModelingDraft.ShowError(error);
        }

        private bool TryCommitDraft(ConstructionDraft draft, out string error, Point3D? origin = null, bool keepEditor = false)
        {
            double[] values;
            bool valid = draft.IsPlacementBasis ? TryReadBasisFrame(draft, out values, out _, out error)
                : IsBasisTransformDraft(draft) ? TryReadBasisAction(draft, out values, out _, out error)
                : BuildDraftPreview(draft, out values, out error, origin) != null;
            if (!valid || !SourcesPane.TryApplyConstructionEdit(draft.CreateEdit(values, forcePlacement: origin.HasValue),
                    out var id, out error))
                return false;

            if (keepEditor && draft.TargetId.HasValue && !draft.IsTransform)
                ReloadBoundDraft(draft, id.Value, -1, draft.Fields.Count + 1);
            else
            {
                ShowModelingDraft(null);
                RestoreConstructionSelection(id);
                if ((draft.IsTransform || draft.IsPlacementBasis || draft.Operation == LuaPrimitiveSignatures.SubtractOperation) && id.HasValue)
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
            if (!draft.IsBoolean || draft.TargetId.HasValue)
                RestoreSelectionBeforeDraft();
            if (draft.IsTransform && _selectionBeforeDraft.Node is Guid id)
                EditPrimitive(id);
        }

        private void ShowModelingDraft(ConstructionDraft draft)
        {
            var previous = ModelingDraft.Draft;
            if (draft != null && !ReferenceEquals(draft, previous))
            {
                draft.IsBasisTransform = draft.IsTransform && SourcesPane.IsBasisAction(draft.TargetId ?? draft.InputId);
                if (draft.UsesModelParameterSnapshot || SourcesPane.IsBasisAction(draft.TargetId ?? draft.InputId))
                    draft.CaptureModelParameters(SourcesPane.SavedParameterSnapshot);
                if (draft.IsNamedTransform)
                    draft.ConfigurePlacements(SourcesPane.TransformPlacementChoices(draft.TargetId, draft.InputId));
                else if (draft.SupportsNamedPlacement)
                    draft.ConfigurePlacements(SourcesPane.PlacementChoices(draft.TargetId));
            }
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
            ModelingDraft.ShowDraft(draft, root,
                root == null ? Array.Empty<ConstructionNode>() : model.GetActions(root.Id).ToArray(), placementSelected);
            ConfigurePipeTab(draft);
            if (previousTarget != draft?.TargetId || previous?.InputId != draft?.InputId)
                RefreshAcceptedGeometry();
        }

    }
}
