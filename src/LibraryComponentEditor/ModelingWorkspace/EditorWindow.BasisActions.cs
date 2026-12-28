using System;
using System.Linq;
using System.Collections.Generic;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private Guid BasisRoot(Guid id)
        {
            var node = _shownConstructionModel?.Nodes.FirstOrDefault(candidate => candidate.Id == id);
            return node == null ? id : _shownConstructionModel.GetSceneSelectionRoot(node).Id;
        }

        private IEnumerable<(Guid Root, Guid Terminal)> BasisTerminals()
        {
            var model = _shownConstructionModel;
            return model == null ? Enumerable.Empty<(Guid, Guid)>() :
                model.Nodes.Where(node => node.Output == ConstructionOutput.Auxiliary &&
                    LuaPrimitiveSignatures.IsBasisOperation(node.Operation))
                .GroupBy(node => model.GetSceneSelectionRoot(node).Id)
                .Select(group => (group.Key, group.Last().Id));
        }

        // If a terminal frame is invalid, an earlier valid version is not
        // a substitute for the actual mutable coordinate system.
        private IEnumerable<(Guid Root, Guid Terminal)> ResolvedBasisTerminals() =>
            BasisTerminals().Where(basis => SourcesPane.GetBasisPreview(basis.Terminal) != null);

        private Guid BasisTerminal(Guid id)
        {
            Guid root = BasisRoot(id);
            foreach (var basis in BasisTerminals())
                if (basis.Root == root)
                    return basis.Terminal;
            return id;
        }

        private IEnumerable<Guid> ResolvedBasisRoots() => ResolvedBasisTerminals().Select(basis => basis.Root);

        private IEnumerable<Guid> SelectedBasisRoots() =>
            Constructions.SelectedRows.Select(row => row.SceneSelectionNodeId)
                .Where(id => id.HasValue && SourcesPane.GetBasisPreview(id.Value) != null)
                .Select(id => BasisRoot(id.Value)).Distinct();

        // Saved coordinate systems are independent scene guides, just like ports.
        // A draft replaces only its own guide, leaving unrelated guides visible.
        private void RefreshLocalBases(Guid? editedId = null, double[] preview = null)
        {
            if (SourcesPane.VisualizationDiagnostic != null)
            {
                Scene.ShowLocalBases(Enumerable.Empty<(Guid?, string, double[])>(), Array.Empty<Guid>());
                return;
            }

            if (SourcesPane.TrialActive || ModelingDraft.Draft is ConstructionDraft draft &&
                draft.SourceText != SourcesPane.LuaText)
            {
                editedId = null;
                preview = null;
            }

            Guid? editedRoot = editedId.HasValue ? BasisRoot(editedId.Value) : (Guid?)null;
            var bases = ResolvedBasisTerminals().Where(basis => basis.Root != editedRoot && IsBodyVisible(basis.Root))
                .Select(basis => ((Guid?)basis.Root, _shownConstructionModel.GetNode(basis.Root).Name, SourcesPane.GetBasisPreview(basis.Terminal)));
            string editedName = BasisName(editedRoot);
            if (preview != null && (!editedRoot.HasValue || editedName != null && IsBodyVisible(editedRoot.Value)))
                bases = bases.Concat(new[] { (editedRoot, editedName, preview) });
            Scene.ShowLocalBases(bases, SelectedBasisRoots());
        }

        private string BasisName(Guid? root) => root.HasValue
            ? _shownConstructionModel?.Nodes.FirstOrDefault(node => node.Id == root.Value)?.Name : null;

        private bool TryReadBasisDraft(ConstructionDraft draft, out double[] values, out string error)
        {
            if (!TryReadDraftValues(draft, out values, out error))
                return false;
            if (!PlacementBasis.IsValid(values))
            {
                error = "Проверьте начало и ненулевые непараллельные векторы X и Z.";
                return false;
            }
            error = null;
            return true;
        }

        private bool TryReadBasisFrame(ConstructionDraft draft, out double[] values, out double[] frame, out string error)
        {
            if (draft.TargetId.HasValue && draft.HasChanges)
                return TryReadBasisAction(draft, out values, out frame, out error);
            frame = null;
            if (!TryReadBasisDraft(draft, out values, out error))
                return false;
            frame = draft.TargetId is Guid target ? SourcesPane.GetBasis(BasisTerminal(target)) : values;
            if (frame == null)
                error = "Не удалось вычислить итоговое положение системы координат.";
            return frame != null;
        }

        // All auxiliary frame cards own the same presentation layer, without
        // ever producing a temporary Solid or publishing geometry.
        private bool TryShowBasisDraft(ConstructionDraft draft)
        {
            bool basis = draft?.IsPlacementBasis == true;
            bool clone = draft?.IsClone == true && SourcesPane.IsBasisAction(draft.TargetId);
            bool transform = IsBasisTransformDraft(draft);
            if (!basis && !clone && !transform)
                return false;

            string error = null;
            double[] values = null, frame = null;
            bool valid = basis ? TryReadBasisFrame(draft, out values, out frame, out error)
                : transform && TryReadBasisAction(draft, out values, out frame, out error);
            if (basis)
                Scene.UpdateBasisPointFrame(valid ? values : null);

            Scene.ShowDraft(null);
            Scene.ShowRotationAxis(transform && valid && ModelingDraft.ShowsCustomAxis ? values : null);
            SetOperandDraftOutline(null);
            if (clone)
                RefreshLocalBases();
            else
                RefreshLocalBases(draft.TargetId ?? draft.InputId,
                    valid && !Scene.IsPickingWorkPlanePoint ? frame : null);
            ModelingDraft.SetCanPickPoint(false);
            ModelingDraft.SetCanApply(valid && (!draft.TargetId.HasValue || draft.HasChanges));
            ModelingDraft.ShowError(basis && Scene.IsPickingWorkPlanePoint ? BasisPointHint : error);
            UpdateModelingActions();
            return true;
        }

        private static bool IsBasisTransformDraft(ConstructionDraft draft) => draft?.IsBasisTransform == true;

        private bool TryReadBasisAction(ConstructionDraft draft, out double[] values, out double[] frame, out string error)
        {
            frame = null;
            if (!draft.TryReadValues(SourcesPane.ParameterValues, out values, out error))
                return false;
            frame = SourcesPane.PreviewBasisAction(draft.CreateEdit(values), out values, out error);
            if (frame == null)
                return false;
            for (int i = 0; i < values.Length; i++)
                draft.Fields[i].SetCalculatedValue(values[i]);
            return true;
        }
    }
}
