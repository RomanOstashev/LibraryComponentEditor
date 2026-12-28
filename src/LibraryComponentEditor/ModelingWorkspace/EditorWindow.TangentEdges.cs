using System;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ModelingWorkspace;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private SolidRecipe _tangentVisibilityRecipe;
        private bool _tangentVisibility;

        private bool TangentEdgesVisible(Guid? input)
        {
            var body = input.HasValue ? SourcesPane.GetDisplayedBody(input.Value) ?? SourcesPane.GetWorkingBody(input.Value) : null;
            // Most results have no explicit hidden flag anywhere in their
            // recipe. Their effective state is known without a mesh evaluation.
            if (body?.MayHaveHiddenTangentEdges != true || body.ExplicitTangentVisibility.HasValue)
            {
                _tangentVisibilityRecipe = null;
                return body?.ExplicitTangentVisibility ?? true;
            }

            // The accepted scene and operand outline may already contain the
            // current trial/saved recipe. Reuse that exact evaluation whenever
            // available; otherwise cache only the selected recipe's state.
            if (TryGetAcceptedRecipePreview(input.Value, body, out var rendered) && rendered != null)
                return rendered.ShowTangentEdges;
            if (_operandSelectionCache.TryGetValue(body, out var operand))
                return operand?.ShowTangentEdges ?? true;

            if (!ReferenceEquals(body, _tangentVisibilityRecipe))
            {
                _tangentVisibilityRecipe = body;
                _tangentVisibility = PrimitivePreview.FromRecipe(body)?.ShowTangentEdges ?? true;
            }
            return _tangentVisibility;
        }

        private void ToggleTangentEdges(Guid input)
        {
            var body = SourcesPane.GetWorkingBody(input);
            if (body == null)
                return;
            string operation = LuaPrimitiveSignatures.TangentEdgesOperation;
            Guid? target = _shownConstructionModel.GetNode(input).Operation == operation ? (Guid?)input : null;
            var request = new ConstructionEditRequest(SourcesPane.LuaText, operation, target,
                new[] { TangentEdgesVisible(input) ? 0d : 1d }, new StyleParameterOption[1],
                inputId: target.HasValue ? null : (Guid?)input, parameterSnapshot: SourcesPane.SavedParameterSnapshot);
            if (!SourcesPane.TryApplyConstructionEdit(request, out var id, out string error))
            {
                ShowConstructionStatus(error);
                return;
            }
            ShowModelingDraft(null);
            RestoreConstructionSelection(id);
        }
    }
}
