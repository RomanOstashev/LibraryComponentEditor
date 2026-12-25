using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private ConstructionModel _shownConstructionModel;
        private Dictionary<Guid, SolidRecipe> _portSurfaceSolids = new Dictionary<Guid, SolidRecipe>();
        private string[] _shownPortNames = Array.Empty<string>();

        private PrimitivePreview PreviewGeometry(ConstructionDraft draft, double[] values) =>
            draft.InputId is Guid input ? PrimitivePreview.FromRecipe(SourcesPane.GetWorkingBody(input), draft.Operation, values)
                : draft.SelectedPlacement is double[] placement
                    ? PrimitivePreview.FromRecipe(new SolidRecipe(draft.Operation, values, Array.Empty<(string, double[])>(), placement: placement))
                    : draft.PlacementId.HasValue ? null : PrimitivePreview.Build(draft.Operation, values);

        private bool _booleanPreviewActive;
        private string _booleanGeometryDiagnostic;
        private string _constructionModelStatus;

        private PrimitivePreview BuildDraftPreview(ConstructionDraft draft, out double[] values, out string error, Point3D? origin = null)
        {
            if (SourcesPane.VisualizationDiagnostic is string warning)
            {
                values = null;
                error = warning;
                return null;
            }

            if (draft.IsBoolean)
            {
                values = Array.Empty<double>();
                if (!LuaPrimitiveSignatures.ValidBooleanCount(draft.Operation, draft.BooleanOperands.Length))
                {
                    error = "Укажите исходное тело; второе станет режущим.";
                    return null;
                }
                if (draft.SourceText != SourcesPane.LuaText || draft.BooleanParameterSnapshot != SourcesPane.SavedParameterSnapshot)
                {
                    error = "Операнды или исходники изменились. Откройте построение заново.";
                    return null;
                }
                if (!SourcesPane.CanBoolean(draft.Operation, draft.BooleanOperands, draft.TargetId))
                {
                    error = "Выберите разные доступные тела в актуальной геометрии.";
                    return null;
                }
                var result = SourcesPane.PreviewBoolean(draft.Operation, draft.BooleanOperands);
                error = result.Error;
                return result.Preview;
            }
            if (!TryReadDraftValues(draft, out values, out error, origin))
                return null;

            if (draft.IsPrism && !PrismPolygon.TryCreate(values, out _, out error))
                return null;

            var geometry = PreviewGeometry(draft, values);
            error = geometry == null ? draft.IsRotation ? "Задайте ненулевое направление оси и допустимый угол."
                : "Проверьте габариты и параметры построения." : null;
            return geometry;
        }

        private bool TryReadDraftValues(ConstructionDraft draft, out double[] values, out string error, Point3D? origin = null)
        {
            if (!draft.TryReadValues(SourcesPane.ParameterValues, out values, out error, origin: origin))
                return false;
            if (!draft.Formulas.Any(formula => formula != null))
                return true;
            values = SourcesPane.PreviewConstructionEdit(draft.CreateEdit(values), out error);
            if (values == null)
                return false;
            for (int i = 0; i < values.Length; i++)
                draft.Fields[i].SetCalculatedValue(values[i]);
            return true;
        }

        private bool TryReadBasisDraft(ConstructionDraft draft, out double[] values, out string error)
        {
            if (!TryReadDraftValues(draft, out values, out error))
                return false;
            if (!PlacementBasis.IsValid(values))
            {
                error = "Проверьте начало и ненулевые непараллельные векторы X и Z.";
                return false;
            }
            error = null;
            return true;
        }

        private void UpdateDraftPreview()
        {
            string error = "";
            var draft = ModelingDraft.Draft;
            bool previousBooleanPreview = _booleanPreviewActive;
            _booleanPreviewActive = false;
            RefreshSelectedLocalBases();
            if (SourcesPane.VisualizationDiagnostic is string warning)
            {
                Scene.ShowLocalBasis(null);
                Scene.SetWorkPlanePicking(false);
                Scene.ShowDraft(null);
                SetOperandDraftOutline(null);
                Scene.ShowRotationAxis(null);
                ModelingDraft.SetCanPickPoint(false);
                ModelingDraft.SetCanApply(false);
                ModelingDraft.ShowError(warning);
                RefreshPortMarker();
                UpdateModelingActions();
                return;
            }
            if (draft?.IsPlacementBasis == true)
            {
                bool valid = TryReadBasisDraft(draft, out var basis, out error);
                Scene.ShowDraft(null);
                Scene.ShowRotationAxis(null);
                SetOperandDraftOutline(null);
                Scene.ShowLocalBasis(valid && !SourcesPane.TrialActive && !Scene.IsPickingWorkPlanePoint
                    ? (!draft.HasChanges && draft.TargetId is Guid basisId ? SourcesPane.GetBasis(BasisTerminal(basisId)) : basis) : null);
                ModelingDraft.SetCanPickPoint(false);
                ModelingDraft.SetCanApply(valid && (!draft.TargetId.HasValue || draft.HasChanges));
                ModelingDraft.ShowError(Scene.IsPickingWorkPlanePoint ? BasisPointHint : error);
                UpdateModelingActions();
                return;
            }
            if (draft?.IsClone == true && SourcesPane.IsBasisAction(draft.TargetId))
            {
                Scene.ShowDraft(null);
                Scene.ShowRotationAxis(null);
                Scene.ShowLocalBasis(SourcesPane.TrialActive ? null : SourcesPane.GetBasis(BasisTerminal(draft.TargetId.Value)));
                SetOperandDraftOutline(null);
                ModelingDraft.SetCanPickPoint(false);
                ModelingDraft.SetCanApply(false);
                ModelingDraft.ShowError(null);
                UpdateModelingActions();
                return;
            }
            if (IsBasisTransformDraft(draft))
            {
                bool valid = TryReadBasisAction(draft, out var valuesInAction, out var frame, out error);
                Scene.ShowDraft(null);
                Scene.ShowRotationAxis(valid && ModelingDraft.ShowsCustomAxis ? valuesInAction : null);
                Scene.ShowLocalBasis(valid && !SourcesPane.TrialActive ? frame : null);
                SetOperandDraftOutline(null);
                ModelingDraft.SetCanPickPoint(false);
                ModelingDraft.SetCanApply(valid && (!draft.TargetId.HasValue || draft.HasChanges));
                ModelingDraft.ShowError(error);
                UpdateModelingActions();
                return;
            }
            if (draft?.IsPort == true)
            {
                Scene.ShowDraft(null);
                SetOperandDraftOutline(null);
                Scene.ShowRotationAxis(null);
                ModelingDraft.SetCanPickPoint(!SourcesPane.HasUnsavedLua && !SourcesPane.TrialActive);
                ModelingDraft.ShowError(SourcesPane.TrialActive ? TrialPortHint
                    : Scene.IsPickingWorkPlanePoint ? PortPointHint : !draft.IsPlacedPort ? ManualPortHint : null);
                RefreshPortMarker();
                UpdateModelingActions();
                return;
            }
            double[] values = null;
            var preview = draft == null || draft.IsClone || draft.IsBoolean && !draft.HasChanges ? null : BuildDraftPreview(draft, out values, out error);
            if (draft?.TargetId is Guid id && draft.SourceText == SourcesPane.LuaText
                && draft.Fields.Any(field => field.IsReadOnly) && !SourcesPane.HasResolvedPrimitive(id))
            {
                preview = null;
                error = "Проверьте связанные параметры построения.";
            }
            bool hidden = draft?.TargetId is Guid target && (SourcesPane.TrialActive || !IsDraftBodyVisible(target)
                || !draft.HasChanges && _shownConstructionModel?.GetRole(target) == ConstructionRole.Operand)
                || draft?.InputId is Guid input && !IsDraftBodyVisible(input);
            if (draft?.IsBoolean == true)
            {
                hidden = false;
                _booleanPreviewActive = preview != null;
            }
            if (previousBooleanPreview || _booleanPreviewActive)
                RefreshAcceptedGeometry();
            if (draft?.TargetId is Guid operandTarget && IsBooleanOperandTarget(operandTarget, visibleOnly: false)
                && !IsBooleanOperandTarget(operandTarget, visibleOnly: true))
                hidden = true;
            Scene.ShowDraft(hidden ? null : preview);
            if (draft?.SelectedPlacement != null)
            {
                if (Scene.IsPickingWorkPlanePoint)
                    Scene.SetWorkPlanePicking(false);
                if (!SourcesPane.TrialActive && ModelingDraft.IsPlacementSelected)
                    Scene.ShowLocalBasis(draft.SelectedPlacement);
            }
            SetOperandDraftOutline(hidden ? null : preview);
            Scene.ShowRotationAxis(!hidden && preview != null && ModelingDraft.ShowsCustomAxis ? values : null);
            ModelingDraft.SetCanPickPoint(draft?.SupportsNamedPlacement == true || CanPickWorkPlanePoint(draft));
            ModelingDraft.SetCanApply(preview != null && (!draft.TargetId.HasValue || draft.HasChanges));
            ModelingDraft.ShowError(draft?.IsClone == true ? "Копия создаётся на месте оригинала. Выберите «Переместить», чтобы разнести тела." : error);
            UpdateModelingActions();
        }

        private void ShowConstructionModel(ConstructionModel model, string status)
        {
            _constructionModelStatus = status;
            var ports = SourcesPane.PlacedPortNames;
            if (!ReferenceEquals(model, _shownConstructionModel) || !_shownPortNames.SequenceEqual(ports))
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
                if (draft?.UsesModelParameterSnapshot == true && (draft.IsPrism || draft.IsPlacementBasis || draft.PlacementId.HasValue || draft.HasPlacementBindingChange))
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
            if (ModelingDraft.Draft?.IsBoolean == true || SourcesPane.VisualizationDiagnostic != null)
                UpdateDraftPreview();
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
            else
                ShowModelingDraft(ConstructionDraftFactory.Create(SourcesPane.LuaText, draft.Operation));
        }

        private void ShowModelGeometryStatus() => ShowConstructionStatus(string.Join(" ",
            new[] { _constructionModelStatus, _booleanGeometryDiagnostic }.Where(message => !string.IsNullOrEmpty(message))));

        private void RefreshAcceptedGeometry()
        {
            var draft = ModelingDraft.Draft;
            var editingId = draft?.IsBoolean == true && !_booleanPreviewActive ? null : draft?.TargetId;
            Guid? beingTransformed = draft?.TargetId == null ? draft?.InputId : null;
            var bodies = SourcesPane.ResultBodies.Where(body => IsBodyVisible(body.Id) && (SourcesPane.TrialActive || draft?.IsClone == true || body.Id != editingId)
                    && body.Id != beingTransformed && !(_booleanPreviewActive && draft?.IsBoolean == true && draft.BooleanOperands.Contains(body.Id))).ToArray();
            _portSurfaceSolids = bodies.ToDictionary(body => body.Id, body => body.Shape);
            var diagnostics = new List<string>();
            var rendered = bodies.Select(body =>
            {
                var preview = PrimitivePreview.FromRecipe(body.Shape);
                if (LuaPrimitiveSignatures.IsBoolean(body.Shape.Operation))
                {
                    string name = _shownConstructionModel?.GetNode(body.Id)?.Name ?? body.Id.ToString();
                    if (preview == null)
                        diagnostics.Add($"Не удалось вычислить сетку булева результата «{name}».");
                    else if (preview.IsEmpty)
                        diagnostics.Add($"Булев результат «{name}» не содержит объёма.");
                }
                return new KeyValuePair<Guid, PrimitivePreview>(body.Id, preview);
            }).ToArray();
            _booleanGeometryDiagnostic = string.Join(" ", diagnostics);
            Scene.ShowAccepted(rendered);
            RefreshOperandSelection();
            ShowModelGeometryStatus();

        }
    }
}
