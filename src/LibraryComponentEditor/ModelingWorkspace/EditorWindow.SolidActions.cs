using System;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ModelingWorkspace;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private Guid? SelectedSolidActionSource() => !Constructions.HasMultipleSelection && Constructions.SelectedPortName == null &&
            ModelingDraft.Draft?.IsPort != true ? _pickedSolid ?? Constructions.SelectedEditorNodeId : null;

        private Guid? SolidActionSource() => CanRunModelingAction && ModelingDraft.Draft?.TargetId.HasValue != false
            ? SelectedSolidActionSource() : null;

        private bool CanRunSolidAction(Guid? source, string operation) =>
            source.HasValue && SourcesPane.CanDerive(source.Value, operation);

        private void RequestSolidAction(string operation)
        {
            var selected = SolidActionSource();
            if (!CanRunSolidAction(selected, operation))
                return;

            if (operation != LuaPrimitiveSignatures.CloneOperation)
            {
                OpenModelingDraft(ConstructionDraftFactory.Create(
                    SourcesPane.LuaText, operation, inputId: selected.Value));
                return;
            }

            var request = new ConstructionEditRequest(SourcesPane.LuaText, operation, null, Array.Empty<double>(),
                Array.Empty<StyleParameterOption>(), inputId: selected.Value);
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
