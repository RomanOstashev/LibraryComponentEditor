using System;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ModelingWorkspace;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private static bool CanPickWorkPlanePoint(ConstructionDraft draft) =>
            draft != null && !draft.PlacementId.HasValue && LuaPrimitiveSignatures.HasEditablePlacement(draft.Operation) && draft.Fields.Skip(draft.OriginIndex).All(field => !field.IsReadOnly);

        private void ToggleWorkPlanePoint()
        {
            if (Scene.IsPickingWorkPlanePoint)
            {
                StopWorkPlanePicking();
                return;
            }

            if (ModelingDraft.Draft?.IsPort == true)
            {
                StartPortPointPicking();
                return;
            }

            if (ModelingDraft.Draft?.IsPlacementBasis == true)
            {
                StartBasisPointPicking();
                return;
            }

            var draft = ModelingDraft.Draft;
            if (!ModelingDraft.FinishInlineInput() || !CanSaveWorkPlanePoint())
                return;
            if (draft?.SupportsNamedPlacement == true)
                ModelingDraft.ShowPlacement();
            if (!CanPickWorkPlanePoint(draft))
                return;

            ModelingDraft.ShowPlacement();
            Scene.SetWorkPlanePicking(true);
            ModelingDraft.ShowError("Щёлкните по плоскости XY. Shift — привязка к сетке 100 мм, Esc — выход из выбора точки.");
        }

        private bool CanPickBasisPoint(ConstructionDraft draft) => draft?.IsPlacementBasis == true
            && !SourcesPane.TrialActive && !SourcesPane.HasUnsavedLua
            && draft.Fields.All(field => !field.IsInputReadOnly);

        private void StartBasisPointPicking()
        {
            if (!ModelingDraft.FinishInlineInput() || !CanPickBasisPoint(ModelingDraft.Draft))
                return;
            Scene.SetPortPointPicking();
            ModelingDraft.ShowError(PortPointHint);
            UpdateModelingActions();
        }

        private void ApplyBasisPoint(ConstructionDraft draft, Point3D point, Vector3D normal)
        {
            if (!CanPickBasisPoint(draft))
                return;
            Scene.SetWorkPlanePicking(false);
            double[] values = PointFrameValues(point, normal);
            ModelingDraft.UpdateDraftAndNotify(() =>
            {
                for (int i = 0; i < values.Length; i++)
                    draft.Fields[i].SetDeferredLiteral(values[i]);
            });
            ApplyModelingDraft(keepEditor: draft.TargetId.HasValue);
        }

        private void StopWorkPlanePicking()
        {
            Scene.SetWorkPlanePicking(false);
            UpdateDraftPreview();
        }

        private bool CanSaveWorkPlanePoint()
        {
            if (ModelingDraft.Draft?.TargetId.HasValue != true || !SourcesPane.HasUnsavedLua)
                return true;
            ModelingDraft.ShowError("Сохраните или отмените правки Lua перед выбором системы координат.");
            return false;
        }

        private void ApplyWorkPlanePoint(Point3D? point)
        {
            if (!Scene.IsPickingWorkPlanePoint)
                return;
            var draft = ModelingDraft.Draft;
            if (!ModelingDraft.FinishInlineInput() || !CanSaveWorkPlanePoint())
                return;
            if (!CanPickWorkPlanePoint(draft))
            {
                StopWorkPlanePicking();
                return;
            }

            if (!point.HasValue)
            {
                ModelingDraft.ShowError("Точка недоступна с этого ракурса. Поверните вид к рабочей плоскости XY.");
                return;
            }

            var hit = point.Value;
            var origin = new Point3D(Math.Round(hit.X, 3), Math.Round(hit.Y, 3), hit.Z);
            bool saved = draft.TargetId is Guid id && !(draft.UsesDeferredEdits && draft.HasChanges)
                ? TryMovePrimitiveOrigin(draft, id, origin, out string error)
                : TryCommitDraft(draft, out error, origin, keepEditor: draft.UsesDeferredEdits && draft.TargetId.HasValue);
            if (!saved)
                ModelingDraft.ShowError(error);
        }

        private bool TryMovePrimitiveOrigin(ConstructionDraft draft, Guid id, Point3D origin, out string error)
        {
            error = "Lua изменился. Откройте карточку построения заново.";
            if (draft.SourceText != SourcesPane.LuaText)
                return false;

            var current = SourcesPane.GetEditablePrimitive(id);
            if (current.Values == null || current.ReadOnly.Skip(draft.OriginIndex).Any(readOnly => readOnly))
                return false;

            ConstructionDraft.SetOrigin(current.Values, origin);
            if (PreviewGeometry(draft, current.Values) == null)
            {
                error = "Габариты выходят за допустимый диапазон.";
                return false;
            }

            var bindings = new StyleParameterOption[current.Values.Length];
            var request = new ConstructionEditRequest(draft.SourceText, draft.Operation, id, current.Values, bindings,
                forcePlacement: true, parameterSnapshot: draft.ModelParameterSnapshot);
            if (!SourcesPane.TryApplyConstructionEdit(request, out _, out error))
                return false;

            ReloadBoundDraft(draft, id, draft.OriginIndex, editedCount: 3);
            return true;
        }
    }
}
