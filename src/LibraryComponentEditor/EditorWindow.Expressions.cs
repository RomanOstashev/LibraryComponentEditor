using System;
using System.Linq;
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
            if (draft.IsPort)
            {
                if (string.IsNullOrWhiteSpace(text.TrimStart('=')))
                    return "Введите число или формулу.";
                ModelingDraft.UpdateDraftAndNotify(() => field.Text = text);
                return null;
            }
            if (text.Length == 0 || text[0] != '=')
            {
                double literal = field.DefaultValue;
                if ((text.Length != 0 && !NumberInput.TryReadReal(text, out literal)) || !field.AcceptsValue(literal))
                    return $"Проверьте значение поля «{field.Label}».";
                if (draft.UsesDeferredEdits)
                {
                    if (field.IsInputReadOnly)
                        return "Выражение Lua нельзя безопасно заменить.";
                    ModelingDraft.UpdateDraftAndNotify(() => field.SetDeferredLiteral(literal));
                }
                else if (field.IsReadOnly && draft.TargetId is Guid existing)
                {
                    if (!SourcesPane.TrySetArgumentLiteral(draft.SourceText, existing, index, literal, out string problem,
                        draft.PlacementId.HasValue ? draft.ModelParameterSnapshot : null))
                        return problem;
                    ReloadBoundDraft(draft, existing, index);
                }
                else
                    ModelingDraft.UpdateDraftAndNotify(() => field.SetLiteral(literal));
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
            if (draft.TargetId is Guid id && !draft.UsesDeferredEdits)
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
            var request = draft.CreateEdit(values, bindings: bindings, formulas: formulas);
            double[] proposed;
            string problemFormula;
            if (draft.IsPlacementBasis || draft.IsBasisTransform)
            {
                if (SourcesPane.PreviewBasisAction(request, out proposed, out problemFormula) == null)
                    return problemFormula ?? "Проверьте итоговое положение системы координат.";
            }
            else
            {
                proposed = SourcesPane.PreviewConstructionEdit(request, out problemFormula);
                if (proposed == null)
                    return problemFormula;
                if (PreviewGeometry(draft, proposed) == null)
                    return "Не удалось построить сетку тела. Проверьте параметры и размещение.";
            }

            if (!draft.TargetId.HasValue || draft.UsesDeferredEdits)
                ModelingDraft.UpdateDraftAndNotify(() => field.ChooseFormula(formula, display, proposed[index]));
            else if (SourcesPane.TryApplyConstructionEdit(request, out var result, out problemFormula))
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
            var next = ConstructionDraftFactory.FromEditable(SourcesPane.LuaText, id, updated);
            next.KeepLiteralEdits(previous, editedIndex, editedCount);
            ShowModelingDraft(next);
            RestoreConstructionSelection(id);
        }

        private string BindPrimitiveParameter(int index, StyleParameterOption parameter)
        {
            var draft = ModelingDraft.Draft;
            if (!draft.Fields[index].AcceptsUnit(parameter))
                return "Единица измерения параметра не подходит для этого поля. В формуле можно использовать отношение величин с одинаковыми единицами.";
            if (!(draft.TargetId is Guid id) || draft.UsesDeferredEdits)
            {
                if (!draft.Fields[index].AcceptsValue(parameter.Value))
                    return "Выберите параметр с положительным значением для габарита.";
                ModelingDraft.ChooseDraftParameter(index, parameter);
                return null;
            }

            if (SourcesPane.HasUnsavedLua)
                return "Сохраните или отмените правки Lua перед привязкой параметра.";

            var block = SourcesPane.GetEditablePrimitive(id);
            if (block.Values == null || draft.SourceText != SourcesPane.LuaText || !block.Bindable[index])
                return "Lua изменился. Откройте карточку построения заново.";

            block.Values[index] = parameter.Value;
            if (PreviewGeometry(draft, block.Values) == null)
                return "Не удалось построить сетку тела. Проверьте параметры и размещение.";

            var bindings = new StyleParameterOption[block.Values.Length];
            bindings[index] = parameter;
            var request = draft.CreateEdit(block.Values, bindings: bindings);
            if (!SourcesPane.TryApplyConstructionEdit(request, out var resultId, out var error))
                return error;

            ReloadBoundDraft(draft, resultId.Value, index);
            return null;
        }

    }
}
