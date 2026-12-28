using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private void RefreshScalePoints(double[] draftValues = null)
        {
            var model = _shownConstructionModel;
            var points = new List<(Point3D Point, bool Active)>();
            if (model == null || SourcesPane.VisualizationDiagnostic != null || Constructions.HasNoSelection)
            {
                Scene.ShowScalePoints(points);
                return;
            }

            var draft = ModelingDraft.Draft;
            Guid? draftScale = draft?.IsScale == true ? draft.TargetId : null;
            bool showDraft = draft?.IsScale == true && !SourcesPane.TrialActive && draftValues?.Length == 6;
            var selected = !Constructions.HasMultipleSelection && _pickedSolid.HasValue
                ? new HashSet<Guid> { _pickedSolid.Value } : SelectedBodyTerminals();
            var visibleOperands = new HashSet<Guid>(GetBooleanOperands(visibleOnly: true).Select(node => node.Id));
            var scales = selected.Where(id => IsBodyVisible(id) &&
                    (model.GetRole(id) == ConstructionRole.Result || visibleOperands.Contains(id)))
                .SelectMany(id => model.SceneSelectionChain(model.GetNode(id)))
                .Where(node => node.Operation == LuaPrimitiveSignatures.ScaleOperation)
                .Select(node => node.Id).Distinct();

            // The marker is the actual fixedPoint passed to Scale at that step, in
            // world coordinates. Later Shift/Rotate/Transform move the solid, not
            // the independent point argument. A Clone is a new physical body.
            foreach (Guid id in scales)
            {
                var recipe = SourcesPane.GetDisplayedBody(id);
                var values = showDraft && id == draftScale ? draftValues
                    : recipe == null || recipe.Steps.Count == 0 ? null : recipe.Steps[recipe.Steps.Count - 1].Values;
                AddPoint(values, Constructions.SelectedEditorNodeId == id || id == draftScale);
            }
            if (showDraft)
                AddPoint(draftValues, true);
            Scene.ShowScalePoints(points);

            void AddPoint(double[] values, bool active)
            {
                if (values?.Length == 6 && values.Take(3).All(NumericValue.IsFinite))
                    points.Add((new Point3D(values[0], values[1], values[2]), active));
            }
        }
    }
}
