using System;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private static bool CanPickWorkPlanePoint(ConstructionDraft draft) =>
            draft != null && draft.Fields.Skip(draft.Fields.Count - 3).All(field => !field.IsReadOnly);

        private void ToggleWorkPlanePoint()
        {
            if (Scene.IsPickingWorkPlanePoint)
            {
                StopWorkPlanePicking();
                return;
            }

            if (!ModelingDraft.FinishInlineInput() || !CanPickWorkPlanePoint(ModelingDraft.Draft))
                return;

            Scene.SetWorkPlanePicking(true);
            ModelingDraft.ShowError("Щёлкните на рабочей плоскости XY. Esc отменяет выбор точки.");
        }

        private void StopWorkPlanePicking()
        {
            Scene.SetWorkPlanePicking(false);
            UpdateDraftPreview();
        }

        private void ApplyWorkPlanePoint(Point3D? point)
        {
            if (!Scene.IsPickingWorkPlanePoint || !ModelingDraft.FinishInlineInput())
                return;
            var draft = ModelingDraft.Draft;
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

            Scene.SetWorkPlanePicking(false);
            var origin = point.Value;
            int start = draft.Fields.Count - 3;
            ModelingDraft.ChangeDraftExpression(() =>
            {
                draft.Fields[start].SetLiteral(Math.Round(origin.X, 3));
                draft.Fields[start + 1].SetLiteral(Math.Round(origin.Y, 3));
                draft.Fields[start + 2].SetLiteral(origin.Z);
            });
        }
    }
}
