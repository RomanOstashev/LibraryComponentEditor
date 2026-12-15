using System;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private string CommitFieldInput(int index, string text)
        {
            var draft = ModelingDraft.Draft;
            var field = draft.Fields[index];
            if (text.Length == 0 || text[0] != '=')
            {
                double literal = field.DefaultValue;
                if ((text.Length != 0 && !NumberInput.TryReadReal(text, out literal)) || !field.AcceptsValue(literal))
                    return $"Проверьте значение поля «{field.Label}».";
                if (field.IsReadOnly && draft.TargetId is Guid existing)
                {
                    if (!SourcesPane.TrySetArgumentLiteral(draft.SourceText, draft.Operation, existing, index, literal, out string problem))
                        return problem;
                    ReloadBoundDraft(draft, existing, index);
                }
                else
                    ModelingDraft.ChangeDraftExpression(() => field.SetLiteral(literal));
                return null;
            }

            string display = text.Substring(1).Trim();
            var options = field.ParameterChoices;
            var parameter = options.FirstOrDefault(option => display == ParameterFormula.DisplayPath(option, options));
            if (parameter != null)
                return BindPrimitiveParameter(index, parameter);

            if (display.Length == 0)
                return "Введите формулу после знака «=».";

            string formula = ParameterFormula.ToLua(display, options);
            double[] values;
            if (draft.TargetId is Guid id)
            {
                if (SourcesPane.HasUnsavedLua)
                    return "Перед изменением формулы сохраните правки Lua.";
                values = SourcesPane.GetEditablePrimitive(id).Values;
                if (values == null)
                    return "Lua изменился. Откройте карточку построения заново.";
            }
            else if (!draft.TryReadValues(SourcesPane.ParameterValues, out values, out string error, index))
                return error;

            var bindings = draft.ParameterBindings;
            var formulas = draft.Formulas;
            bindings[index] = null;
            formulas[index] = formula;
            var proposed = SourcesPane.PreviewFormulas(draft.SourceText, draft.Operation, draft.TargetId, values, bindings, formulas, out string problemFormula, draft.InputId);
            if (proposed == null)
                return problemFormula;
            if (PreviewGeometry(draft, proposed) == null)
                return "Габариты выходят за допустимый диапазон.";

            if (!draft.TargetId.HasValue)
                ModelingDraft.ChangeDraftExpression(() => field.ChooseFormula(formula, display, proposed[index]));
            else if (SourcesPane.TryApplyPrimitive(draft.SourceText, draft.Operation, draft.TargetId, values, bindings, out var result, out problemFormula, formulas))
                ReloadBoundDraft(draft, result.Value, index);
            else
                return problemFormula;

            return null;
        }

        private void ReloadBoundDraft(ConstructionDraft previous, Guid id, int editedIndex, int editedCount = 1)
        {
            var updated = SourcesPane.GetEditablePrimitive(id);
            if (updated.Values == null)
                return;
            var next = PrimitivePreview.CreateDraft(SourcesPane.LuaText, updated.Operation, id, updated.Values, updated.ReadOnly,
                updated.Bindable, updated.BoundParameters, updated.Formulas, updated.InputId);
            next.KeepLiteralEdits(previous, editedIndex, editedCount);
            ShowModelingDraft(next);
            RestoreConstructionSelection(id);
        }

        private PrimitivePreview PreviewGeometry(ConstructionDraft draft, double[] values) =>
            draft.InputId is Guid input ? PrimitivePreview.FromRecipe(SourcesPane.GetWorkingBody(input), draft.Operation, values)
                : PrimitivePreview.Build(draft.Operation, values);

        private PrimitivePreview BuildDraftPreview(ConstructionDraft draft, out double[] values, out string error, Point3D? origin = null)
        {
            if (!draft.TryReadValues(SourcesPane.ParameterValues, out values, out error, origin: origin))
                return null;

            if (draft.Formulas.Any(formula => formula != null))
            {
                values = SourcesPane.PreviewFormulas(draft.SourceText, draft.Operation, draft.TargetId, values, draft.ParameterBindings,
                    draft.Formulas, out error, draft.InputId);
                if (values == null)
                    return null;
                for (int i = 0; i < values.Length; i++)
                    draft.Fields[i].SetCalculatedValue(values[i]);
            }

            var geometry = PreviewGeometry(draft, values);
            error = geometry == null ? draft.IsRotation ? "Задайте ненулевое направление оси и допустимый угол."
                : "Проверьте габариты и параметры построения." : null;
            return geometry;
        }
    }
}
