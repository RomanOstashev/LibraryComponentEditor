using System;
using System.IO;
using System.Linq;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ConstructionTree.Lua;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private DispatcherOperation _pendingPortEdit;

        private void InitializePortEditing()
        {
            Ports.ChangeSaved += (before, after, undo, redo) =>
            {
                SourcesPane.RecordParametersChange(before, after, undo, redo);
                ConfigurePipeTab(ModelingDraft.Draft);
            };
            Ports.PrepareScriptEdit = SourcesPane.PreparePortScriptEdit;
            Ports.PrepareStructureGuard = SourcesPane.CaptureStructuralHistoryGuard;
            Ports.RequireCleanPortDraft = () =>
            {
                if (ModelingDraft.Draft?.IsPort == true && HasDraftChanges)
                    throw new IOException("Сначала завершите или отмените правку в карточке порта.");
            };
            Ports.LinkedChangeSaved += (before, after, undo, redo, script) =>
            {
                if (!script.HasChanges)
                {
                    SourcesPane.RecordLinkedParameterChange(before, after, undo, redo, script);
                    ConfigurePipeTab(ModelingDraft.Draft);
                    return;
                }
                if (ModelingDraft.Draft?.IsPort == true)
                    ShowModelingDraft(null);
                SourcesPane.RecordLinkedParameterChange(before, after, undo, redo, script);
                Constructions.RestorePortSelection(redo?.Name);
                RefreshPortMarker();
                UpdateModelingActions();
            };
            Ports.PreparePortRemoval = SourcesPane.PreparePortRemovalGuard;
            Ports.PortSelectionChanged += () =>
            {
                RefreshPortMarker();
                UpdatePortTool();
                UpdateContextActions();
            };
            ModelingTools.PortRequested += RequestPortPlacement;
            ModelingTools.ReversePortAxisRequested += ReverseSelectedPortAxis;
            ModelingDraft.PortEditFinished += QueuePortEdit;
            ModelingDraft.PortNavigationEditFinished += CommitPortNavigationEdit;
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
            ModelingTools.SetPortAction(CanRunModelingAction && SourcesPane.VisualizationDiagnostic == null &&
                !SourcesPane.TrialActive && Ports.SelectedPortName != null);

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
                Scene.ClearBodySelection();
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

        private (Point3D Origin, Vector3D Normal)? ResolvePortSurface(Guid body, RayMeshGeometry3DHitTestResult hit, bool snap)
        {
            if (!_renderedBodyRecipes.TryGetValue(body, out var recipe))
                return null;
            return LuaPrimitiveSignatures.IsBoolean(recipe.Operation)
                ? BooleanPortSurface.At(hit, snap)
                : PrimitivePreview.PortSurfaceAt(recipe, hit.PointHit, snap);
        }

        private void ApplyPortPoint(Point3D? point, Vector3D normal)
        {
            var draft = ModelingDraft.Draft;
            if (draft?.IsPort != true
                || SourcesPane.TrialActive || !ModelingDraft.FinishInlineInput()
                || SourcesPane.HasUnsavedLua)
                return;
            if (!point.HasValue)
            {
                ModelingDraft.ShowError("Точка недоступна с этого ракурса. Щёлкните по телу или поверните вид к плоскости XY.");
                return;
            }

            double[] values = Scene3D.SceneViewport.PointFrameValues(point.Value, normal);
            Scene.SetWorkPlanePicking(false);
            ModelingDraft.UpdateDraftAndNotify(() =>
            {
                for (int i = 0; i < values.Length; i++)
                    draft.Fields[i].SetLiteral(values[i]);
            });
            ApplyPortDraft(draft);
        }

        private bool CanCommitPortEdit(ConstructionDraft draft) => !_closing && !_closed
            && ModelingDraft.Draft == draft && draft?.IsPlacedPort == true && draft.HasChanges
            && !Scene.IsPickingWorkPlanePoint;

        private void CancelPendingPortEdit()
        {
            _pendingPortEdit?.Abort();
            _pendingPortEdit = null;
        }

        private void QueuePortEdit()
        {
            var draft = ModelingDraft.Draft;
            if (!CanCommitPortEdit(draft))
                return;
            CancelPendingPortEdit();
            _pendingPortEdit = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                _pendingPortEdit = null;
                if (CanCommitPortEdit(draft) && ModelingDraft.FinishInlineInput())
                    ApplyPortDraft(draft);
            }));
        }

        private void CommitPortNavigationEdit()
        {
            // Explicit field navigation must not leave a delayed autosave targeting
            // the next input. Save/reload before the card focuses the next value.
            CancelPendingPortEdit();
            var draft = ModelingDraft.Draft;
            if (CanCommitPortEdit(draft))
                ApplyPortDraft(draft);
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

    }
}
