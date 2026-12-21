using System;
using System.Linq;
using LibraryComponentEditor.Files;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private const string PortPointHint = "Щёлкните по телу или по плоскости XY. Shift — шаг 100 мм на XY, Esc — выход из выбора точки.";

        private void UpdatePortTool() => ModelingTools.SetPortAction(CanRunModelingAction && Ports.SelectedPortName != null);

        private bool ConfirmPortDraftDiscard() => ModelingDraft.Draft?.IsPort != true || !HasDraftChanges
            || ConfirmationWindow.Confirm(this, "Несохранённое размещение",
                "Отбросить изменения в параметрах порта?", "Отбросить");

        private void RequestPortPlacement()
        {
            if (Ports.SelectedPortName is string name)
                SelectPortForPlacement(name);
        }

        private string ReassignPortPlacement(string replacement)
        {
            var draft = ModelingDraft.Draft;
            if (draft?.IsPlacedPort != true || HasDraftChanges)
                return "Сначала завершите правку параметров порта.";

            string error = SourcesPane.ReassignPortPlacement(draft.PortName, replacement, draft.SourceText);
            if (error != null)
                return error;
            Ports.RestoreSelection(new TemplateSelection(TemplateSelectionKind.Port, replacement));
            Constructions.RestorePortSelection(replacement);
            OpenPortDraft(replacement);
            return null;
        }

        private void SelectPortForPlacement(string name)
        {
            if (!CanRunModelingAction)
                return;
            if (ModelingDraft.Draft?.PortName != name)
            {
                Constructions.RestorePortSelection(name);
                _pickedSolid = null;
                Scene.SelectBody(null);
                OpenPortDraft(name);
            }
            if (ModelingDraft.Draft?.PortName == name)
                StartPortPointPicking();
        }

        private void OpenPortDraft(string name)
        {
            var fields = SourcesPane.GetPortFields(name, out string error);
            if (fields == null)
            {
                ShowConstructionStatus(error);
                return;
            }
            OpenModelingDraft(ConstructionDraft.ForPort(name, SourcesPane.LuaText,
                SourcesPane.PlacedPortNames.Contains(name, StringComparer.Ordinal), fields));
            ModelingDraft.SetPortChoices(Ports.Entries);
        }

        private void StartPortPointPicking()
        {
            if (!ModelingDraft.FinishInlineInput())
                return;
            if (SourcesPane.HasUnsavedLua)
            {
                ModelingDraft.ShowError("Сохраните или отмените правки Lua перед выбором точки порта.");
                return;
            }

            Scene.SetPortPointPicking();
            ModelingDraft.ShowError(PortPointHint);
        }

        private void ApplyPortPoint(ConstructionDraft draft, Point3D? point)
        {
            if (!ModelingDraft.FinishInlineInput() || SourcesPane.HasUnsavedLua)
                return;
            if (!point.HasValue)
            {
                ModelingDraft.ShowError("Точка недоступна с этого ракурса. Щёлкните по телу или поверните вид к плоскости XY.");
                return;
            }

            var hit = point.Value;
            Scene.SetWorkPlanePicking(false);
            ModelingDraft.UpdateDraftAndNotify(() =>
            {
                draft.Fields[0].SetLiteral(Math.Round(hit.X, 3));
                draft.Fields[1].SetLiteral(Math.Round(hit.Y, 3));
                draft.Fields[2].SetLiteral(Math.Round(hit.Z, 3));
            });
            ApplyPortDraft(draft);
        }

        private void QueuePortEdit()
        {
            var draft = ModelingDraft.Draft;
            if (draft?.IsPlacedPort != true || !draft.HasChanges || Scene.IsPickingWorkPlanePoint)
                return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (!_closing && !_closed && ModelingDraft.Draft == draft && !Scene.IsPickingWorkPlanePoint
                    && ModelingDraft.FinishInlineInput())
                    ApplyPortDraft(draft);
            }));
        }

        private bool TrySavePortBeforeChangingSelection(ConstructionDraft draft) =>
            draft.IsPlacedPort && !Scene.IsPickingWorkPlanePoint && ModelingDraft.FinishInlineInput()
            && SavePortDraft(draft) == null;

        private string SavePortDraft(ConstructionDraft draft) => SourcesPane.SavePortPlacement(draft.PortName,
            draft.SourceText, draft.Fields.Select(field => field.Text).ToArray());

        private void ApplyPortDraft(ConstructionDraft draft)
        {
            Scene.SetWorkPlanePicking(false);
            if (draft.IsPlacedPort && !draft.HasChanges)
                return;

            var error = SavePortDraft(draft);
            if (error != null)
            {
                ModelingDraft.ShowError(error);
                return;
            }
            Constructions.RestorePortSelection(draft.PortName);
            OpenPortDraft(draft.PortName);
        }

        private string VisiblePortName =>
            ModelingDraft.Draft?.PortName ?? Constructions.SelectedPortName ?? Ports.SelectedPortName;

        private void SelectVisiblePort()
        {
            string name = VisiblePortName;
            if (name == null)
                return;
            Constructions.RestorePortSelection(name);
            ActivateConstructionSelection();
        }

        private void RefreshPortMarker()
        {
            var draft = ModelingDraft.Draft;
            Point3D? origin = null;
            if (draft?.IsPort == true && !SourcesPane.TrialActive && draft.Fields.Take(3).Any(field => field.HasChanges)
                && NumberInput.TryReadReal(draft.Fields[0].Text, out var x)
                && NumberInput.TryReadReal(draft.Fields[1].Text, out var y)
                && NumberInput.TryReadReal(draft.Fields[2].Text, out var z))
                origin = new Point3D(x, y, z);
            Scene.ShowPortMarker(SourcesPane.GetPortPreview(VisiblePortName), origin,
                draft?.IsPort == true || Constructions.SelectedPortName != null);
        }
    }
}
