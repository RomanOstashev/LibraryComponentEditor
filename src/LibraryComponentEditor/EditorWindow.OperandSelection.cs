using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private readonly Dictionary<SolidRecipe, PrimitivePreview> _operandSelectionCache =
            new Dictionary<SolidRecipe, PrimitivePreview>();

        // Follow consuming relationships from published results, not references from independent copies.
        // The operand terminal (including applied transforms) is what the Boolean actually consumed.
        private IEnumerable<ConstructionNode> GetBooleanOperands(bool visibleOnly)
        {
            var model = _shownConstructionModel;
            if (model == null)
                yield break;

            var pending = new Stack<ConstructionNode>(model.ResultSolids.Where(node => !visibleOnly || IsBodyVisible(node.Id)));
            var visited = new HashSet<Guid>();
            var operands = new HashSet<Guid>();
            while (pending.Count != 0)
            {
                var node = pending.Pop();
                if (!visited.Add(node.Id))
                    continue;

                foreach (var input in node.Inputs.Where(input => input.ConsumesSolid))
                {
                    var child = model.GetNode(input.NodeId);
                    if (LuaPrimitiveSignatures.IsBoolean(node.Operation) &&
                        model.GetRole(child.Id) != ConstructionRole.Result && operands.Add(child.Id))
                        yield return child;
                    // A separately published body has its own visibility and selection.
                    if (model.GetRole(child.Id) != ConstructionRole.Result)
                        pending.Push(child);
                }
            }
        }

        private ConstructionNode[] SceneBodyTerminals() => _shownConstructionModel == null
            ? Array.Empty<ConstructionNode>()
            : _shownConstructionModel.ResultSolids.Concat(GetBooleanOperands(visibleOnly: false)).ToArray();

        private IEnumerable<ConstructionNode> BodySelectionTargets(ConstructionRow row, ConstructionNode[] terminals)
        {
            if (row.PortName != null || !(row.SceneSelectionNodeId is Guid id))
                return Array.Empty<ConstructionNode>();

            // An explicit operand reference or terminal transformation specifies
            // that version of a body. An ordinary branch root can represent
            // several versions and must highlight all, not silently choose one.
            var exact = terminals.FirstOrDefault(node => node.Id == id);
            if (exact != null && (row.IsOperandLink || LuaPrimitiveSignatures.IsTransform(exact.Operation)))
                return new[] { exact };

            return terminals.Where(node => _shownConstructionModel.SceneSelectionChain(node).Any(part => part.Id == id));
        }

        private HashSet<Guid> SelectedBodyTerminals(ConstructionNode[] terminals) =>
            new HashSet<Guid>(Constructions.SelectedRows.SelectMany(row => BodySelectionTargets(row, terminals))
                .Select(node => node.Id));

        private bool IsBooleanOperandTarget(Guid id, bool visibleOnly) => GetBooleanOperands(visibleOnly)
            .Any(node => _shownConstructionModel.SceneSelectionChain(node).Any(part => part.Id == id));

        private ConstructionDraft _operandOutlineDraft;
        private PrimitivePreview _operandOutlinePreview;

        private void SetOperandDraftOutline(PrimitivePreview preview)
        {
            _operandOutlineDraft = ModelingDraft.Draft;
            _operandOutlinePreview = preview;
            RefreshOperandSelection();
        }

        private void RefreshOperandSelection()
        {
            var model = _shownConstructionModel;
            var draft = ModelingDraft.Draft;
            if (!ReferenceEquals(draft, _operandOutlineDraft))
            {
                _operandOutlineDraft = null;
                _operandOutlinePreview = null;
            }
            var selected = SelectedBodyTerminals(SceneBodyTerminals());
            var previews = new List<PrimitivePreview>();
            var current = new HashSet<SolidRecipe>();
            if (model != null && selected.Count != 0)
            {
                // A saved operand may be edited in its own draft. Never draw the old selection
                // outline on top of a changed/invalid draft; use the current phantom instead.
                var dirtyTarget = !SourcesPane.TrialActive && draft?.HasChanges == true ? draft.TargetId : null;
                bool dirtyAdded = false;
                foreach (var node in GetBooleanOperands(visibleOnly: true))
                {
                    if (!IsBodyVisible(node.Id) || !selected.Contains(node.Id))
                        continue;
                    if (dirtyTarget.HasValue && model.SceneSelectionChain(node).Any(part => part.Id == dirtyTarget.Value))
                    {
                        if (!dirtyAdded && _operandOutlinePreview != null)
                            previews.Add(_operandOutlinePreview);
                        dirtyAdded = true;
                        continue;
                    }
                    if (_booleanPreviewActive)
                        continue;

                    var recipe = SourcesPane.GetDisplayedBody(node.Id);
                    if (recipe == null)
                        continue;
                    current.Add(recipe);
                    if (!_operandSelectionCache.TryGetValue(recipe, out var preview))
                        _operandSelectionCache[recipe] = preview = PrimitivePreview.FromRecipe(recipe);
                    if (preview != null && !preview.IsEmpty)
                        previews.Add(preview);
                }
            }

            // Keep at most the selected/current recipes, including across trial changes and reopen.
            foreach (var recipe in _operandSelectionCache.Keys.Where(recipe => !current.Contains(recipe)).ToArray())
                _operandSelectionCache.Remove(recipe);

            Scene.ShowOperandSelection(previews);
        }
    }
}
