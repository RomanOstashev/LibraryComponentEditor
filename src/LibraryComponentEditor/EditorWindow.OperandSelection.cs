using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private readonly Dictionary<SolidRecipe, PrimitivePreview> _operandSelectionCache =
            new Dictionary<SolidRecipe, PrimitivePreview>();

        private ConstructionDraft _operandOutlineDraft;
        private PrimitivePreview _operandOutlinePreview;

        private void SetOperandDraftOutline(PrimitivePreview preview)
        {
            _operandOutlineDraft = ModelingDraft.Draft;
            _operandOutlinePreview = preview;
            RefreshOperandSelection();
        }

        private void RefreshOperandSelection(ISet<Guid> selected = null)
        {
            var model = _shownConstructionModel;
            var draft = ModelingDraft.Draft;
            if (!ReferenceEquals(draft, _operandOutlineDraft))
            {
                _operandOutlineDraft = null;
                _operandOutlinePreview = null;
            }
            selected = selected ?? SelectedBodyTerminals();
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
