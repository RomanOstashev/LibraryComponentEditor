using System;
using System.IO;
using System.Linq;
using LibraryComponentEditor.Files;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private void InitializePortEditing()
        {
            Ports.ChangeSaved += (before, after, undo, redo) =>
            {
                SourcesPane.RecordParametersChange(before, after, undo, redo);
                ConfigurePipeTab(ModelingDraft.Draft);
            };
            Ports.PrepareScriptEdit = SourcesPane.PreparePortScriptEdit;
            Ports.RequireCleanPortDraft = () =>
            {
                if (ModelingDraft.Draft?.IsPort == true && HasDraftChanges)
                    throw new IOException("Сначала завершите или отмените правку в карточке порта.");
            };
            Ports.LinkedChangeSaved += (before, after, undo, redo, script) =>
            {
                if (ModelingDraft.Draft?.IsPort == true)
                    ShowModelingDraft(null);
                SourcesPane.RecordLinkedParameterChange(before, after, undo, redo, script);
                Constructions.RestorePortSelection(redo?.Name);
                RefreshPortMarker();
                UpdateModelingActions();
            };
            Ports.RequireUnplacedPort = SourcesPane.RequirePortWithoutLuaReferences;
            Ports.PortSelectionChanged += () =>
            {
                RefreshPortMarker();
                UpdatePortTool();
                UpdateContextActions();
            };
            ModelingTools.PortRequested += RequestPortPlacement;
            ModelingTools.ReversePortAxisRequested += ReverseSelectedPortAxis;
            ModelingDraft.PortEditFinished += QueuePortEdit;
            ModelingDraft.InitialPortApplyRequested += ApplyModelingDraft;
            ModelingDraft.ReassignPort = ReassignPortPlacement;
            Scene.PortPointRequested += ApplyPortPoint;
            Scene.ResolvePortSurface = ResolvePortSurface;
            Scene.PortSelectionRequested += SelectScenePort;
        }

        private const string PortPointHint = "Щёлкните по телу или сетке. Shift — центр плоской грани или узел сетки; Esc — выход.";
        private const string ManualPortHint = "Введите координаты и нажмите Enter, чтобы разместить порт.";
        private const string TrialPortHint = "Завершите проверку типоразмера, чтобы выбрать точку порта в 3D.";

        private void UpdatePortTool() =>
            ModelingTools.SetPortAction(CanRunModelingAction && !SourcesPane.TrialActive && Ports.SelectedPortName != null);

        private bool CanReverseSelectedPortAxis() => CanRunModelingAction && !Scene.IsPickingWorkPlanePoint
            && SourcesPane.CanReversePortAxis(Constructions.SelectedPortName);

        private void ReverseSelectedPortAxis()
        {
            if (!CanReverseSelectedPortAxis())
                return;
            string name = Constructions.SelectedPortName;
            var draft = ModelingDraft.Draft;
            string expectedScript = draft?.PortName == name ? draft.SourceText : SourcesPane.LuaText;
            bool keepPipeTab = ModelingDraft.IsPipeConnectionSelected;
            string error = SourcesPane.ReversePortAxis(name, expectedScript, out bool sourcesChanged);
            if (error != null)
            {
                if (sourcesChanged)
                {
                    ShowModelingDraft(null);
                    if (SourcesPane.PlacedPortNames.Contains(name, StringComparer.Ordinal))
                        ReloadPortDraft(name, keepPipeTab);
                    else
                        RestoreConstructionSelection(null, clearSelection: true);
                    UpdateModelingActions();
                }
                ShowConstructionStatus(error);
                return;
            }
            ReloadPortDraft(name, keepPipeTab);
        }

        private void ReloadPortDraft(string name, bool keepPipeTab)
        {
            Constructions.RestorePortSelection(name);
            OpenPortDraft(name);
            if (keepPipeTab)
                ModelingDraft.SelectPipeConnectionTab();
        }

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
            if (SourcesPane.TrialActive)
            {
                ModelingDraft.ShowError(TrialPortHint);
                return;
            }
            if (!ModelingDraft.FinishInlineInput())
                return;
            if (SourcesPane.HasUnsavedLua)
            {
                ModelingDraft.ShowError("Сохраните или отмените правки Lua перед выбором точки порта.");
                return;
            }

            Scene.SetPortPointPicking();
            ModelingDraft.ShowError(PortPointHint);
            UpdatePortTool();
            UpdateContextActions();
        }

        private (Point3D Origin, Vector3D Normal)? ResolvePortSurface(Guid body, Point3D point, bool snap) =>
            _portSurfaceSolids.TryGetValue(body, out var recipe) ? PrimitivePreview.PortSurfaceAt(recipe, point, snap) : null;

        private void ApplyPortPoint(Point3D? point, Vector3D normal)
        {
            var draft = ModelingDraft.Draft;
            if (draft?.IsPort != true || SourcesPane.TrialActive || !ModelingDraft.FinishInlineInput()
                || SourcesPane.HasUnsavedLua)
                return;
            if (!point.HasValue)
            {
                ModelingDraft.ShowError("Точка недоступна с этого ракурса. Щёлкните по телу или поверните вид к плоскости XY.");
                return;
            }

            var hit = point.Value;
            // Project a stable world axis onto the tangent plane for the local X direction.
            var reference = Math.Abs(normal.X) < 0.9 ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0);
            var tangent = reference - Vector3D.DotProduct(reference, normal) * normal;
            tangent.Normalize();
            double[] values = { Math.Round(hit.X, 3), Math.Round(hit.Y, 3), Math.Round(hit.Z, 3),
                normal.X, normal.Y, normal.Z, tangent.X, tangent.Y, tangent.Z };
            Scene.SetWorkPlanePicking(false);
            ModelingDraft.UpdateDraftAndNotify(() =>
            {
                for (int i = 0; i < values.Length; i++)
                    draft.Fields[i].SetLiteral(values[i]);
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
            bool keepPipeTab = ModelingDraft.IsPipeConnectionSelected;
            Scene.SetWorkPlanePicking(false);
            if (draft.IsPlacedPort && !draft.HasChanges)
                return;

            var error = SavePortDraft(draft);
            if (error != null)
            {
                ModelingDraft.ShowError(error);
                return;
            }
            ReloadPortDraft(draft.PortName, keepPipeTab);
        }

        private void SelectScenePort(string name)
        {
            if (Scene.AdditiveSelection)
                Constructions.ChooseSceneRow(null, name, additive: true);
            else
            {
                Constructions.RestorePortSelection(name);
                ActivateConstructionSelection();
            }
        }

        private void RefreshPortMarker()
        {
            var draft = ModelingDraft.Draft;
            Point3D? origin = null;
            if (draft?.IsPort == true && IsPortVisible(draft.PortName) && !Scene.IsPickingWorkPlanePoint && !SourcesPane.TrialActive && draft.Fields.Take(3).Any(field => field.HasChanges)
                && NumberInput.TryReadReal(draft.Fields[0].Text, out var x)
                && NumberInput.TryReadReal(draft.Fields[1].Text, out var y)
                && NumberInput.TryReadReal(draft.Fields[2].Text, out var z))
                origin = new Point3D(x, y, z);
            var placed = SourcesPane.PlacedPortNames;
            var placements = placed.Where(IsPortVisible).Select(name => (name, SourcesPane.GetPortPreview(name)));
            var inspected = Ports.SelectedPortName;
            Ports.ShowPlacementStatus(inspected == null ? null : !placed.Contains(inspected, StringComparer.Ordinal)
                ? "Положение не задано" : SourcesPane.GetPortPreview(inspected)?.Length >= 6
                    ? "Положение задано" : "Положение задано, но не вычислено");
            var selected = Constructions.SelectedRows.Select(row => row.PortName).Where(name => name != null);
            if (draft?.PortName != null)
                selected = selected.Concat(new[] { draft.PortName });
            Scene.ShowSelectedPortMarkers(placements, selected, origin);
        }
    }
}
