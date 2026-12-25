using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private Guid BasisTerminal(Guid id)
        {
            var node = _shownConstructionModel?.Nodes.FirstOrDefault(candidate => candidate.Id == id);
            if (node == null)
                return id;
            return _shownConstructionModel.Nodes.LastOrDefault(candidate =>
                candidate.Output == ConstructionOutput.Auxiliary && candidate.LuaName == node.LuaName &&
                SourcesPane.IsBasisAction(candidate.Id))?.Id ?? id;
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
