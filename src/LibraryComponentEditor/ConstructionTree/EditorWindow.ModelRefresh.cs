using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private ConstructionModel _shownConstructionModel;
        private string[] _shownPortNames = Array.Empty<string>();
        private string _constructionModelStatus;

        private void ShowConstructionModel(ConstructionModel model, string status)
        {
            _constructionModelStatus = status;
            var ports = SourcesPane.PlacedPortNames;
            bool modelChanged = !ReferenceEquals(model, _shownConstructionModel) || !_shownPortNames.SequenceEqual(ports);
            if (modelChanged)
            {
                _shownConstructionModel = model;
                _shownPortNames = ports;
                if (_pickedSolid.HasValue && !model.ResultSolids.Any(node => node.Id == _pickedSolid))
                    _pickedSolid = null;
                bool wasMultiple = Constructions.HasMultipleSelection;
                Constructions.ShowModel(model, SourcesPane.GetPortRows());
                RefreshVisibilityRows();
                RefreshAcceptedGeometry();
                RefreshSceneSelection();
                // Unsupported source has no editable model. Close a clean editor
                // and keep dirty input isolated; never request another parse to
                // reload an old construction ID from inside this notification.
                var draft = ModelingDraft.Draft;
                if (SourcesPane.VisualizationDiagnostic != null)
                {
                    if (draft != null && !HasDraftChanges)
                        ShowModelingDraft(null);
                    draft = null;
                }
                if (draft?.RefreshesFromModelSnapshot == true)
                    RefreshDeferredDraftFromModel(draft);
                else if (draft?.IsBoolean == true && draft.TargetId is Guid subtraction && !draft.HasChanges &&
                    (draft.SourceText != SourcesPane.LuaText || draft.BooleanParameterSnapshot != SourcesPane.SavedParameterSnapshot))
                {
                    ShowModelingDraft(CreateSavedSubtraction(subtraction));
                }
                else if (draft?.TargetId is Guid target && !draft.HasChanges && draft.SourceText != SourcesPane.LuaText)
                {
                    var block = SourcesPane.GetEditablePrimitive(target);
                    if (block.Values != null)
                        ReloadBoundDraft(draft, target, -1);
                }
                else if (draft != null && draft.SourceText == SourcesPane.LuaText
                    && draft.Fields.Any(field => field.IsReadOnly))
                {
                    var block = draft.TargetId is Guid id ? SourcesPane.GetEditablePrimitive(id) : default;
                    if (block.Values == null || block.Operation == draft.Operation && block.Values.Length == draft.Fields.Count)
                        ModelingDraft.RefreshReadOnlyValues(SourcesPane.ParameterValues, block.Values, block.BoundParameters, block.Formulas);
                }
                ReconcileSelectionAfterModelRefresh(wasMultiple);
            }

            RefreshPortMarker();
            RefreshTrialOptions();
            var activeDraft = ModelingDraft.Draft;
            if (activeDraft?.IsBoolean == true || SourcesPane.VisualizationDiagnostic != null ||
                modelChanged && (activeDraft?.IsPlacementBasis == true || IsBasisTransformDraft(activeDraft)
                    || activeDraft?.IsDeferredSolidTransform == true))
                UpdateDraftPreview();
            else if (modelChanged && activeDraft != null)
                RefreshLocalBases();
            ShowModelGeometryStatus();
            UpdateModelingActions();
        }

        private void RefreshDeferredDraftFromModel(ConstructionDraft draft)
        {
            if (HasDraftChanges || draft.SourceText == SourcesPane.LuaText &&
                draft.ModelParameterSnapshot == SourcesPane.SavedParameterSnapshot)
                return;

            if (draft.TargetId is Guid target)
            {
                if (SourcesPane.GetEditablePrimitive(target).Values != null)
                    ReloadBoundDraft(draft, target, -1);
                else
                    ShowModelingDraft(null);
            }
            else if (draft.IsDeferredSolidTransform)
                // A new action owns an input body. Do not silently recreate
                // it as an unrelated draft without the original input.
                ShowModelingDraft(null);
            else
                ShowModelingDraft(ConstructionDraftFactory.Create(SourcesPane.LuaText, draft.Operation));
        }

        private void ShowModelGeometryStatus() => ShowConstructionStatus(string.Join(" ",
            new[] { _constructionModelStatus, _booleanGeometryDiagnostic }.Where(message => !string.IsNullOrEmpty(message))));

    }
}
