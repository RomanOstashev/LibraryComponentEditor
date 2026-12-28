using System;
using System.Linq;
using System.Collections.Generic;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ModelingWorkspace;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private Guid? SelectedSolidActionSource()
        {
            if (_shownConstructionModel == null || Constructions.SelectedRows.Count != 1
                || Constructions.SelectedPortName != null || ModelingDraft.Draft?.IsPort == true)
                return null;
            if (_pickedSolid.HasValue)
                return _pickedSolid;

            if (Constructions.SelectedRows.Single().SceneSelectionNodeId is Guid basisId && SourcesPane.IsBasisAction(basisId))
            {
                return BasisTerminal(basisId);
            }

            // A copy or primitive row identifies the physical body, not the
            // pre-transform Lua binding. Apply new actions to its unique terminal.
            var matches = BodySelectionTargets(Constructions.SelectedRows.Single(), SceneBodyTerminals()).ToArray();
            return matches.Length == 1 ? (Guid?)matches[0].Id : null;
        }

        private Guid? SolidActionSource() => CanRunModelingAction && ModelingDraft.Draft?.TargetId.HasValue != false
            ? SelectedSolidActionSource() : null;

        private bool CanRunSolidAction(Guid? source, string operation) =>
            source.HasValue && SourcesPane.CanDerive(source.Value, operation);

        private Guid[] SelectedBooleanOperands()
        {
            var model = _shownConstructionModel;
            if (model == null || !Constructions.HasMultipleSelection)
                return Array.Empty<Guid>();
            // Membership alone never establishes source/cutter order. Resolve each row to
            // exactly one physical body, with an explicit role choice in the next step.
            var terminals = SceneBodyTerminals();
            var result = new HashSet<Guid>();
            foreach (var row in Constructions.SelectedRows)
            {
                var id = row.SceneSelectionNodeId;
                var node = id.HasValue ? model.Nodes.FirstOrDefault(candidate => candidate.Id == id.Value) : null;
                if (node?.Output != ConstructionOutput.Solid || row.PortName != null)
                    return Array.Empty<Guid>();
                // Resolve the same terminal that the accepted mesh or operand outline
                // represents. A root and its transformation row may select the same
                // body; a root matching several terminal versions is ambiguous.
                var matching = BodySelectionTargets(row, terminals).ToArray();
                if (matching.Length > 1)
                    return Array.Empty<Guid>();
                result.Add(matching.Length == 1 ? matching[0].Id : node.Id);
            }
            return result.OrderBy(id => model.GetNode(id).Name, StringComparer.Ordinal).ToArray();
        }

        private bool CanRunBooleanAction(string operation, Guid[] operands) =>
            CanRunModelingAction && ModelingDraft.Draft == null && SourcesPane.CanBoolean(operation, operands);

        private void RequestBooleanAction(string operation)
        {
            var operands = SelectedBooleanOperands();
            if (!CanRunBooleanAction(operation, operands))
                return;
            // Opening the draft disables the command button. Transfer keyboard focus before
            // that happens so WPF cannot move Enter to an unrelated inspector/source control.
            Scene.FocusModelingSurface();
            OpenModelingDraft(ConstructionDraft.ForBoolean(SourcesPane.LuaText, operation,
                operands.Select(id => (id, _shownConstructionModel.GetNode(id).Name)).ToArray(), SourcesPane.SavedParameterSnapshot));
        }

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
            if (_portSurfaceSolids.TryGetValue(input.Value, out var renderedRecipe) &&
                ReferenceEquals(body, renderedRecipe) && Scene.AcceptedBodyPreview(input.Value) is PrimitivePreview rendered)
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

        private void RequestSolidAction(string operation)
        {
            if (LuaPrimitiveSignatures.IsBoolean(operation))
            {
                RequestBooleanAction(operation);
                return;
            }
            var selected = SolidActionSource();
            if (!CanRunSolidAction(selected, operation))
                return;

            if (operation == LuaPrimitiveSignatures.TangentEdgesOperation)
            {
                ToggleTangentEdges(selected.Value);
                return;
            }

            if (operation != LuaPrimitiveSignatures.CloneOperation)
            {
                OpenModelingDraft(ConstructionDraftFactory.Create(
                    SourcesPane.LuaText, operation, inputId: selected.Value));
                return;
            }

            var request = new ConstructionEditRequest(SourcesPane.LuaText, operation, null, Array.Empty<double>(),
                Array.Empty<StyleParameterOption>(), inputId: selected.Value, parameterSnapshot: SourcesPane.SavedParameterSnapshot);
            if (!SourcesPane.TryApplyConstructionEdit(request, out var id, out string error))
            {
                ShowConstructionStatus(error);
                return;
            }
            ShowModelingDraft(null);
            RestoreConstructionSelection(id);
            if (id.HasValue)
                EditPrimitive(id.Value);
        }
    }
}
