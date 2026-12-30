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
        private Dictionary<Guid, SolidRecipe> _renderedBodyRecipes = new Dictionary<Guid, SolidRecipe>();

        // A missing mesh for a current accepted recipe means the evaluation
        // failed or is empty; a missing recipe means the body is not currently
        // rendered (for example it is replaced by the draft).
        private bool TryGetAcceptedRecipePreview(Guid id, SolidRecipe recipe, out PrimitivePreview preview)
        {
            preview = null;
            if (!_renderedBodyRecipes.TryGetValue(id, out var renderedRecipe) || !ReferenceEquals(recipe, renderedRecipe))
                return false;
            preview = Scene.AcceptedBodyPreview(id);
            return true;
        }

        private PrimitivePreview PreviewGeometry(ConstructionDraft draft, double[] values) =>
            draft.InputId is Guid input ? PrimitivePreview.FromRecipe(SourcesPane.GetWorkingBody(input), draft.Operation, draft.IsNamedTransform ? draft.SelectedPlacement : values)
                : draft.SelectedPlacement is double[] placement
                    ? PrimitivePreview.FromRecipe(new SolidRecipe(draft.Operation, values, Array.Empty<(string, double[])>(), placement: placement))
                    : draft.PlacementId.HasValue ? null : PrimitivePreview.Build(draft.Operation, values);

        private bool _booleanPreviewActive;
        private string _meshGeometryDiagnostic;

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
                    error = draft.Operation == LuaPrimitiveSignatures.SubtractOperation
                        ? "Выберите исходное тело, затем режущее тело."
                        : draft.Operation == LuaPrimitiveSignatures.UniteOperation
                            ? "Выберите не менее двух тел для объединения."
                            : "Выберите два тела для пересечения.";
                    return null;
                }
                if (draft.SourceText != SourcesPane.LuaText || draft.BooleanParameterSnapshot != SourcesPane.SavedParameterSnapshot)
                {
                    error = "Операнды или исходники изменились. Откройте карточку построения заново.";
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
            if (draft.IsDeferredSolidTransform && (draft.SourceText != SourcesPane.LuaText ||
                draft.ModelParameterSnapshot != SourcesPane.SavedParameterSnapshot ||
                draft.IsNamedTransform && draft.SelectedPlacement == null))
            {
                values = null;
                error = draft.IsNamedTransform ? "Выберите доступную систему координат в актуальной модели."
                    : "Исходники изменились. Отмените масштабирование и откройте карточку заново.";
                return null;
            }
            if (!TryReadDraftValues(draft, out values, out error, origin))
                return null;

            if (draft.IsPrism && !draft.PlacementId.HasValue && !PrismPolygon.TryCreate(values, out _, out error))
                return null;

            var geometry = PreviewGeometry(draft, values);
            error = geometry == null ? draft.IsRotation ? "Не удалось построить сетку после поворота. Проверьте ненулевое направление оси, угол и параметры тела."
                : "Не удалось построить сетку тела. Проверьте параметры и размещение." : null;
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

        private void UpdateDraftPreview()
        {
            string error = "";
            var draft = ModelingDraft.Draft;
            bool previousBooleanPreview = _booleanPreviewActive;
            _booleanPreviewActive = false;
            if (draft?.IsScale != true)
                RefreshScalePoints();
            if (SourcesPane.VisualizationDiagnostic is string warning)
            {
                if (draft?.IsScale == true)
                    RefreshScalePoints();
                RefreshLocalBases();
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
            if (TryShowBasisDraft(draft))
                return;
            RefreshLocalBases();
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
            if (draft?.SelectedPlacement != null && Scene.IsPickingWorkPlanePoint)
                Scene.SetWorkPlanePicking(false);
            SetOperandDraftOutline(hidden ? null : preview);
            Scene.ShowRotationAxis(!hidden && preview != null && ModelingDraft.ShowsCustomAxis ? values : null);
            if (draft?.IsScale == true)
                RefreshScalePoints(!hidden && preview != null ? values : null);
            ModelingDraft.SetCanPickPoint(CanPickWorkPlanePoint(draft));
            ModelingDraft.SetCanApply(preview != null && (!draft.TargetId.HasValue || draft.HasChanges));
            ModelingDraft.ShowError(draft?.IsClone == true ? "Копия совпадает с исходным телом. Чтобы разнести тела, выберите «Переместить»." : error);
            UpdateModelingActions();
        }

        private void RefreshAcceptedGeometry()
        {
            var draft = ModelingDraft.Draft;
            var editingId = draft?.IsBoolean == true && !_booleanPreviewActive ? null : draft?.TargetId;
            Guid? beingTransformed = draft?.TargetId == null ? draft?.InputId : null;
            var bodies = SourcesPane.ResultBodies.Where(body => IsBodyVisible(body.Id) && (SourcesPane.TrialActive || draft?.IsClone == true || body.Id != editingId)
                    && body.Id != beingTransformed && !(_booleanPreviewActive && draft?.IsBoolean == true && draft.BooleanOperands.Contains(body.Id))).ToArray();
            _renderedBodyRecipes = bodies.ToDictionary(body => body.Id, body => body.Shape);
            var diagnostics = new List<string>();
            var rendered = bodies.Select(body =>
            {
                var preview = PrimitivePreview.FromRecipe(body.Shape);
                string name = _shownConstructionModel?.GetNode(body.Id)?.Name ?? body.Id.ToString();
                bool boolean = LuaPrimitiveSignatures.IsBoolean(body.Shape.Operation);
                if (preview == null)
                    diagnostics.Add(boolean ? $"Не удалось вычислить сетку булева результата «{name}»."
                        : $"Не удалось вычислить сетку тела «{name}».");
                else if (boolean && preview.IsEmpty)
                    diagnostics.Add($"Булев результат «{name}» не содержит объёма.");
                return new KeyValuePair<Guid, PrimitivePreview>(body.Id, preview);
            }).ToArray();
            _meshGeometryDiagnostic = string.Join(" ", diagnostics);
            Scene.ShowAccepted(rendered);
            RefreshOperandSelection();
            ShowModelGeometryStatus();

        }
    }
}
