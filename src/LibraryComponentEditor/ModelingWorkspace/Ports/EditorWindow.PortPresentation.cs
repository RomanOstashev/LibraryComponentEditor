using System;
using System.Linq;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private void SelectScenePort(string name)
        {
            if (Scene.AdditiveSelection)
                Constructions.ToggleSceneRows(null, name, row => row.PortName == name);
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
            if (SourcesPane.VisualizationDiagnostic == null && draft?.IsPort == true && IsPortVisible(draft.PortName) && !Scene.IsPickingWorkPlanePoint && !SourcesPane.TrialActive && draft.Fields.Take(3).Any(field => field.HasChanges)
                && NumberInput.TryReadReal(draft.Fields[0].Text, out var x)
                && NumberInput.TryReadReal(draft.Fields[1].Text, out var y)
                && NumberInput.TryReadReal(draft.Fields[2].Text, out var z))
                origin = new Point3D(x, y, z);
            var placed = SourcesPane.PlacedPortNames;
            var placements = placed.Where(IsPortVisible).Select(name => (name, SourcesPane.GetPortPreview(name)));
            var inspected = Ports.SelectedPortName;
            Ports.ShowPlacementStatus(inspected == null ? null : SourcesPane.VisualizationDiagnostic != null
                ? "Предпросмотр недоступен" : !placed.Contains(inspected, StringComparer.Ordinal)
                ? "Положение не задано" : SourcesPane.GetPortPreview(inspected)?.Length >= 6
                    ? "Положение задано" : "Положение задано, но не вычислено");
            var selected = Constructions.SelectedRows.Select(row => row.PortName).Where(name => name != null);
            if (draft?.PortName != null)
                selected = selected.Concat(new[] { draft.PortName });
            Scene.ShowPortMarkers(placements, selected, origin);
        }
    }
}
