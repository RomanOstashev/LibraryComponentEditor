using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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
        private GridLength _portRowHeight = new GridLength(1, GridUnitType.Star);

        private void ShowPrimitiveDraft(string operation)
        {
            var current = ModelingDraft.Draft;
            if (current?.Operation == operation && !current.TargetId.HasValue)
            {
                CancelModelingDraft();
                return;
            }

            if (HasDraftChanges && !ConfirmationWindow.Confirm(this, "Несохранённое построение",
                "Отбросить изменения и выбрать другой инструмент?", "Отбросить"))
                return;

            OpenModelingDraft(ConstructionDraftFactory.Create(SourcesPane.LuaText, operation));
        }

        private void EditPrimitive(Guid id)
        {
            if (ModelingDraft.Draft != null)
                return;
            var node = _shownConstructionModel?.Nodes.FirstOrDefault(candidate => candidate.Id == id);
            if (node?.Operation == LuaPrimitiveSignatures.CloneOperation)
            {
                OpenModelingDraft(ConstructionDraftFactory.Create(SourcesPane.LuaText, node.Operation, id));
                return;
            }

            var block = SourcesPane.GetEditablePrimitive(id);
            if (block.Values != null)
                OpenModelingDraft(ConstructionDraftFactory.FromEditable(SourcesPane.LuaText, id, block));
        }

        private void OpenModelingDraft(ConstructionDraft draft)
        {
            _selectionBeforeDraft = Constructions.SelectedEditorNodeId;
            _pickedSolidBeforeDraft = _pickedSolid;
            _templateSelectedBeforeDraft = Constructions.IsTemplateSelected;
            _portBeforeDraft = Constructions.SelectedPortName;
            ShowModelingDraft(draft);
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
            if (BuildDraftPreview(draft, out var values, out error, origin) == null
                || !SourcesPane.TryApplyConstructionEdit(draft.CreateEdit(values, forcePlacement: origin.HasValue),
                    out var id, out error))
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
            RestoreSelectionBeforeDraft();
            if (draft.IsTransform && _selectionBeforeDraft is Guid id)
                EditPrimitive(id);
        }

        private void ShowModelingDraft(ConstructionDraft draft)
        {
            var previous = ModelingDraft.Draft;
            var previousTarget = previous?.TargetId;
            bool port = draft?.IsPort == true;
            SetDraftPane(ModelingDraftRow, ModelingDraftSplitter, draft != null && !port, ref _draftRowHeight);
            SetDraftPane(PortDraftRow, PortDraftSplitter, port, ref _portRowHeight);
            var host = port ? PortDraftHost : ModelingDraftHost;
            if (draft != null && !host.Children.Contains(ModelingDraft))
            {
                ((Grid)ModelingDraft.Parent).Children.Remove(ModelingDraft);
                host.Children.Add(ModelingDraft);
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

        private static void SetDraftPane(RowDefinition row, UIElement splitter,
            bool open, ref GridLength previousHeight)
        {
            if (open == (splitter.Visibility == Visibility.Visible))
                return;
            if (open)
            {
                row.Height = previousHeight;
                row.MinHeight = DraftPaneMinimumHeight;
            }
            else
            {
                previousHeight = row.Height;
                row.MinHeight = 0;
                row.Height = new GridLength(0);
            }
            splitter.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
