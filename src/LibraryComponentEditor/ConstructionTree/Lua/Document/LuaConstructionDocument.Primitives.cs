using System;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        internal Change PreparePrimitive(string source, string operation, Guid? id, double[] values, StyleParameterOption[] bindings,
            out string error, string[] formulas = null, Guid? inputId = null, bool forcePlacement = false)
        {
            if (LuaPrimitiveSignatures.IsTransform(operation) || operation == LuaPrimitiveSignatures.CloneOperation)
                return PrepareDerived(source, operation, id, inputId, values, bindings, formulas, out error);

            error = "Для текущего Lua нельзя безопасно применить построение. Проверьте синтаксис и связанные параметры.";
            string text = MakePrimitiveEdit(source, operation, id, values, bindings, formulas, out string name, ref error, forcePlacement);
            if (text == null)
                return null;

            var analysis = _parser.Analyze(text);
            int index = Array.FindIndex(analysis.Constructions, entry => entry.Name == name && entry.Operation == operation);
            if (analysis.Diagnostic != null || index < 0)
            {
                error = analysis.Diagnostic ?? "Выражение недоступно в месте использования. Проверьте имена и порядок объявления.";
                return null;
            }
            var snapshot = CreateSnapshot(analysis);
            var proposed = snapshot.Values.GetPrimitive(index);
            if (snapshot.Values.FormulaDiagnostic != null)
            {
                error = snapshot.Values.FormulaDiagnostic;
                return null;
            }

            if (proposed == null || values.Where((value, i) => formulas?[i] == null && value != proposed[i]).Any()
                || !MatchesParameterBindings(analysis, index, bindings)
                || (!id.HasValue && (analysis.PublishedSolids == null || !analysis.PublishedSolids.Contains(index))))
            {
                error = "Построение не удалось связать с Lua. Черновик сохранён.";
                return null;
            }

            return new Change(text, snapshot, name, proposed);
        }

        private static bool MatchesParameterBindings(LuaAnalysis analysis, int index, StyleParameterOption[] bindings)
        {
            var numbers = analysis.Constructions[index].Numbers;
            for (int i = 0; i < bindings.Length; i++)
            {
                var binding = bindings[i];
                if (binding == null)
                    continue;
                var reference = i < numbers.Length ? LuaParameterLocals.FindReference(analysis, numbers[i]) : null;
                if (reference?.Group.Name != binding.Group || reference.Parameter.Name != binding.Name)
                    return false;
            }
            return true;
        }

        private string MakePrimitiveEdit(string source, string operation, Guid? id, double[] values, StyleParameterOption[] bindings, string[] formulas,
            out string name, ref string error, bool forcePlacement)
        {
            name = null;
            int dimensions = LuaPrimitiveSignatures.Dimensions(operation).Count;
            if (!IsCurrent(source) || !LuaPrimitiveSignatures.HasEditablePlacement(operation)
                || values.Length != dimensions + 3 || bindings.Length != values.Length
                || values.Any(value => double.IsNaN(value) || double.IsInfinity(value))
                || values.Take(dimensions).Any(value => value <= 0))
                return null;

            if (!id.HasValue)
            {
                var publication = _snapshot.Analysis.Publication;
                if (publication == null)
                    return null;
                int ordinal = Model.Nodes.Count(node => node.Operation == operation
                    && node.Source.Start < publication.Offset) + 1;
                var locals = new LuaParameterLocals(_snapshot.Analysis, publication.SolidOffset, 0);
                var references = ResolvePrimitiveExpressions(bindings, formulas, locals, publication.SolidOffset, ref error);
                if (references == null)
                    return null;
                var text = PrimitiveLuaEdit.Create(source, publication, Model.ResultSolids.Select(node => _snapshot.EntryFor(node.Id).SolidName), _snapshot.Analysis.Identifiers,
                    ordinal, operation, dimensions, values, references, out name, forcePlacement);
                return locals.InsertDeclarations(text);
            }

            var entry = _snapshot.EditableEntryFor(id.Value);
            if (entry?.Operation != operation)
                return null;

            name = entry.Name;
            var before = GetPrimitiveValues(id.Value);
            if (before == null)
                return null;
            var parameterLocals = new LuaParameterLocals(_snapshot.Analysis, entry.Start, entry.ParameterScopeOffset);
            var parameterReferences = ResolvePrimitiveExpressions(bindings, formulas, parameterLocals, entry.Start, ref error);
            if (parameterReferences == null)
                return null;
            return parameterLocals.InsertDeclarations(PrimitiveLuaEdit.Edit(source, entry, dimensions, before, values, parameterReferences, forcePlacement));
        }

        internal bool TryGetNumberEdit(string text, Guid id, int index, double value,
            out LuaSourceRange range, out string replacement)
        {
            range = null;
            replacement = null;
            var entry = _snapshot.EditableEntryFor(id);
            if (!IsCurrent(text) || entry == null || index < 0 || index >= entry.Numbers.Length
                || double.IsNaN(value) || double.IsInfinity(value))
                return false;

            var argument = entry.Numbers[index];
            if (!argument.CanEditLiteral || (index < LuaPrimitiveSignatures.Dimensions(entry.Operation).Count && value <= 0))
                return false;

            range = new LuaSourceRange(argument.Start, argument.Length);
            replacement = LuaTextEdits.FormatNumber(value);
            return true;
        }
    }
}
