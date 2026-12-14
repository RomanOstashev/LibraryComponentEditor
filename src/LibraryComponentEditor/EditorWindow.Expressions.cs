using System;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private void OpenFormula(int index)
        {
            var draft = ModelingDraft.Draft;
            if (draft == null || index < 0 || index >= draft.Fields.Count || !draft.Fields[index].CanEditExpression)
                return;

            string error = null;
            double[] values;
            var bindings = draft.ParameterBindings;
            var formulas = draft.Formulas;
            if (draft.TargetId is Guid id)
            {
                if (SourcesPane.HasUnsavedLua)
                {
                    ModelingDraft.ShowError("Перед изменением формулы сохраните правки Lua.");
                    return;
                }
                values = SourcesPane.GetEditableBlock(id).Values;
                if (values == null)
                    return;
            }
            else if (!draft.TryReadValues(SourcesPane.ParameterValues, out values, out error, index))
            {
                ModelingDraft.ShowError(error);
                return;
            }

            bindings[index] = null;
            var dialog = new FormulaWindow(draft.Fields[index].Label, draft.Fields[index].HasParameter
                ? "" : draft.Fields[index].Text, expression =>
                {
                    formulas[index] = expression;
                    var proposed = SourcesPane.PreviewFormulas(draft.SourceText, draft.TargetId, values, bindings, formulas, out string problem);
                    if (proposed != null && BoxPreview.Build(proposed) == null)
                        return (null, "Габариты выходят за допустимый диапазон.");
                    return (proposed?[index], problem);
                }) { Owner = this };
            if (dialog.ShowDialog() != true)
                return;

            if (!draft.TargetId.HasValue)
                ModelingDraft.ChangeDraftExpression(() => draft.Fields[index].ChooseFormula(dialog.Expression, dialog.Value));
            else if (SourcesPane.TryApplyBlock(draft.SourceText, draft.TargetId, values, bindings, out var result, out error, formulas))
                ReloadBoundDraft(draft, result.Value, index);
            else
                ModelingDraft.ShowError(error);
        }

        private void FreezeArgument(int index)
        {
            var draft = ModelingDraft.Draft;
            if (draft == null || index < 0 || index >= draft.Fields.Count || !draft.Fields[index].CanFreeze)
                return;
            if (draft.TargetId is Guid id)
            {
                if (SourcesPane.TryFreezeArgument(draft.SourceText, id, index, out string error))
                    ReloadBoundDraft(draft, id, index);
                else
                    ModelingDraft.ShowError(error);
            }
            else if (BuildDraftPreview(draft, out var values, out string error) != null)
                ModelingDraft.ChangeDraftExpression(() => draft.Fields[index].FreezeDraft(values[index]));
            else
                ModelingDraft.ShowError(error);
        }

        private void ReloadBoundDraft(ConstructionDraft previous, Guid id, int editedIndex)
        {
            var updated = SourcesPane.GetEditableBlock(id);
            if (updated.Values == null)
                return;
            var next = BoxPreview.CreateDraft(SourcesPane.LuaText, id, updated.Values, updated.ReadOnly,
                updated.Bindable, updated.BoundParameters, updated.Formulas);
            next.KeepLiteralEdits(previous, editedIndex);
            ShowModelingDraft(next);
            RestoreConstructionSelection(id);
        }

        private MeshGeometry3D BuildDraftPreview(ConstructionDraft draft, out double[] values, out string error)
        {
            if (!draft.TryReadValues(SourcesPane.ParameterValues, out values, out error))
                return null;

            if (draft.Formulas.Any(formula => formula != null))
            {
                values = SourcesPane.PreviewFormulas(draft.SourceText, draft.TargetId, values, draft.ParameterBindings,
                    draft.Formulas, out error);
                if (values == null)
                    return null;
                for (int i = 0; i < values.Length; i++)
                    draft.Fields[i].SetCalculatedValue(values[i]);
            }

            var geometry = draft.BuildPreview(values);
            error = geometry == null ? "Габариты выходят за допустимый диапазон." : null;
            return geometry;
        }
    }
}
