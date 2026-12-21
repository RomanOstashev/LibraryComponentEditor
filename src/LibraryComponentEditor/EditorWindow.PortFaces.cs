using System;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private const string PortFaceHint = "Щёлкните по грани параллелепипеда или торцу цилиндра. Esc — выход.";

        private void TogglePortFacePicking()
        {
            if (Scene.IsPickingPortFace)
            {
                StopWorkPlanePicking();
                return;
            }
            if (ModelingDraft.Draft?.IsPort != true || !ModelingDraft.FinishInlineInput() || SourcesPane.HasUnsavedLua)
                return;
            Scene.SetPortFacePicking();
            ModelingDraft.ShowError(PortFaceHint);
        }

        private void ApplyPortFace(Guid? body, Point3D? point)
        {
            var draft = ModelingDraft.Draft;
            if (draft?.IsPort != true || !Scene.IsPickingPortFace)
                return;
            var recipe = body.HasValue ? SourcesPane.ResultBodies.FirstOrDefault(item => item.Id == body.Value).Shape : null;
            int face = point.HasValue ? PrimitivePreview.FaceAt(recipe, point.Value) : 0;
            if (face == 0)
            {
                ModelingDraft.ShowError("Нет однозначной плоской грани. Выберите внутреннюю часть грани или торца.");
                return;
            }
            var error = SourcesPane.SavePortFace(draft.PortName, draft.SourceText, body.Value, face);
            if (error != null)
            {
                ModelingDraft.ShowError(error);
                return;
            }
            Scene.SetWorkPlanePicking(false);
            Constructions.RestorePortSelection(draft.PortName);
            OpenPortDraft(draft.PortName);
        }
    }
}
