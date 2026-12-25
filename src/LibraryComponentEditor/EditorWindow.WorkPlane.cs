using System;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ModelingWorkspace;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.Scene3D;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private static bool CanPickWorkPlanePoint(ConstructionDraft draft) =>
            draft != null && LuaPrimitiveSignatures.UsesCenterPoint(draft.Operation) && draft.Fields.Skip(draft.OriginIndex).All(field => !field.IsReadOnly);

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

            var draft = ModelingDraft.Draft;
            if (!ModelingDraft.FinishInlineInput() || !CanSaveWorkPlanePoint())
                return;
            if (draft?.SupportsNamedPlacement == true)
            {
                ModelingDraft.ShowPlacement();
                return;
            }
            if (!CanPickWorkPlanePoint(draft))
                return;

            ModelingDraft.ShowPlacement();
            Scene.SetWorkPlanePicking(true);
            ModelingDraft.ShowError("Щёлкните по плоскости XY. Shift — привязка к сетке 100 мм, Esc — выход из выбора точки.");
        }

        private const string BasisPointHint = "Щёлкните по телу или сетке. Shift — центр плоской грани или узел сетки; Esc — ручной ввод.";

        private bool CanPickBasisPoint(ConstructionDraft draft) => draft?.IsPlacementBasis == true && !draft.TargetId.HasValue
            && !SourcesPane.TrialActive && !SourcesPane.HasUnsavedLua
            && draft.Fields.All(field => !field.IsInputReadOnly);

        private void StartBasisPointPicking()
        {
            if (!ModelingDraft.FinishInlineInput() || !CanPickBasisPoint(ModelingDraft.Draft))
                return;
            bool valid = TryReadBasisDraft(ModelingDraft.Draft, out var basis, out _);
            Scene.SetBasisPointPicking(valid ? basis : null);
            RefreshLocalBases();
            ModelingDraft.ShowError(BasisPointHint);
            UpdateModelingActions();
        }

        private void ApplyBasisPoint(Point3D? point, Vector3D? normal)
        {
            var draft = ModelingDraft.Draft;
            if (!Scene.IsPickingWorkPlanePoint || !ModelingDraft.FinishInlineInput() || !CanPickBasisPoint(draft))
                return;
            if (!point.HasValue)
            {
                ModelingDraft.ShowError("Точка недоступна с этого ракурса. Щёлкните по телу или поверните вид к плоскости XY.");
                return;
            }

            // The grid determines only the origin; keep the user's preset or
            // entered axis expressions. Solid placement uses its actual normal.
            double[] gridFrame = null;
            if (!normal.HasValue && !TryReadBasisDraft(draft, out gridFrame, out string error))
            {
                ModelingDraft.ShowError(error);
                return;
            }
            double[] values = SceneViewport.BasisPointFrameValues(point.Value, normal, gridFrame);
            if (!PlacementBasis.IsValid(values))
            {
                ModelingDraft.ShowError("Проверьте начало и ненулевые непараллельные векторы X и Z.");
                return;
            }
            Scene.SetWorkPlanePicking(false);
            ModelingDraft.UpdateDraftAndNotify(() =>
            {
                int count = normal.HasValue ? values.Length : 3;
                for (int i = 0; i < count; i++)
                    draft.Fields[i].SetDeferredLiteral(values[i]);
            });
            ApplyModelingDraft();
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
