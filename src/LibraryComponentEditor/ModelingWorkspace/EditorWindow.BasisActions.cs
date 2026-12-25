using System;
using System.Linq;
using System.Collections.Generic;
using LibraryComponentEditor.ConstructionTree;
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

        private IEnumerable<(Guid Root, Guid Terminal)> ResolvedBasisTerminals()
        {
            var model = _shownConstructionModel;
            return model == null ? Enumerable.Empty<(Guid, Guid)>() :
                model.Nodes.Where(node => node.Output == ConstructionOutput.Auxiliary &&
                    SourcesPane.GetBasisPreview(node.Id) != null)
                .GroupBy(node => model.GetSceneSelectionRoot(node).Id)
                .Select(group => (group.Key, group.Last().Id));
        }

        private Guid BasisTerminal(Guid id)
        {
            Guid root = BasisRoot(id);
            foreach (var basis in ResolvedBasisTerminals())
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
                Scene.ShowLocalBases(Enumerable.Empty<double[]>());
                return;
            }

            if (SourcesPane.TrialActive)
            {
                editedId = null;
                preview = null;
            }

            Guid? editedRoot = editedId.HasValue ? BasisRoot(editedId.Value) : (Guid?)null;
            var bases = ResolvedBasisTerminals().Where(basis => basis.Root != editedRoot && IsBodyVisible(basis.Root))
                .Select(basis => SourcesPane.GetBasisPreview(basis.Terminal));
            if (preview != null && (!editedRoot.HasValue || IsBodyVisible(editedRoot.Value)))
                bases = bases.Concat(new[] { preview });
            Scene.ShowLocalBases(bases);
        }

        private bool IsBasisTransformDraft(ConstructionDraft draft) => draft?.IsTransform == true &&
            SourcesPane.IsBasisAction(draft.TargetId ?? draft.InputId);

        private bool TryReadBasisAction(ConstructionDraft draft, out double[] values, out double[] frame, out string error)
        {
            frame = null;
            if (!TryReadDraftValues(draft, out values, out error))
                return false;
            frame = SourcesPane.PreviewBasisAction(draft.CreateEdit(values), out error);
            return frame != null;
        }
    }
}
