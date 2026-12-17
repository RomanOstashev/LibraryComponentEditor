using System;
using System.Collections.Generic;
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

        internal Change PrepareRemoval(string source, Guid id, out string error)
        {
            string text = MakeRemoval(source, id, out error);
            if (text == null)
                return null;

            error = "Удаление изменит связанные построения. Проверьте Lua и публикацию геометрии.";
            var analysis = _parser.Analyze(text);
            if (analysis.Diagnostic != null)
                return null;

            var candidate = CreateSnapshot(analysis);
            return MatchesRemoval(id, candidate) ? new Change(text, candidate, Model.GetNode(id).Name) : null;
        }

        internal Change PrepareCascadeRemoval(string source, Guid id, out string error)
        {
            error = "Выберите распознанное построение в актуальном дереве.";
            if (!CanRemove(source, id))
                return null;

            // Work on an isolated document: neither the source nor the original snapshot
            // changes unless every dependent can be removed safely.
            var order = Model.GetRemovalOrder(id).ToArray();
            var working = new LuaConstructionDocument(_parser)
            {
                _parameters = _parameters,
                _parsedText = source,
                _snapshot = _snapshot
            };
            foreach (var node in order)
            {
                var change = working.PrepareRemoval(working._parsedText, node.Id, out error);
                if (change == null)
                    return null;
                working.Accept(change);
            }
            return new Change(working._parsedText, working._snapshot, Model.GetNode(id).Name);
        }

        private string MakeRemoval(string text, Guid id, out string error)
        {
            error = "Выберите распознанное построение в актуальном дереве.";
            if (!CanRemove(text, id))
                return null;

            var entry = _snapshot.EntryFor(id);
            var dependents = Model.GetDependents(id).Select(node => $"«{node.Name}»").ToArray();
            if (dependents.Length != 0)
            {
                error = $"Построение «{entry.Name}» используется в построениях {string.Join(", ", dependents)}.";
                return null;
            }
            int index = _snapshot.IndexOf(id);
            if (_snapshot.Analysis.OtherReferences.Contains(index))
            {
                error = $"Построение «{entry.Name}» используется во фрагменте Lua.";
                return null;
            }

            error = "Исходные тела операции недоступны в месте публикации геометрии.";
            var released = ReleasedInputs(id).Select(input => _snapshot.IndexOf(input)).ToArray();
            return ConstructionLuaRemoval.Apply(text, entry, index, released, _snapshot.Analysis);
        }

        private bool MatchesRemoval(Guid id, LuaConstructionSnapshot proposed)
        {
            if (!Model.Nodes.Where(node => node.Id != id)
                .Select(node => (node.Name, node.Operation))
                .SequenceEqual(proposed.Analysis.Constructions.Select(node => (node.Name, node.Operation))))
                return false;

            var expected = Model.ResultSolids.Where(node => node.Id != id).Select(node => node.Id);
            if (Model.GetRole(id) == ConstructionRole.Result)
                expected = expected.Union(ReleasedInputs(id));
            return expected.Select(Model.GetNode).Select(node => node.Name).OrderBy(name => name, StringComparer.Ordinal)
                .SequenceEqual(proposed.Model.ResultSolids.Select(node => node.Name).OrderBy(name => name, StringComparer.Ordinal));
        }

        private IEnumerable<Guid> ReleasedInputs(Guid id) => Model.GetNode(id).Inputs
            .Where(input => input.ConsumesSolid && !Model.HasOtherSolidConsumer(input.NodeId, id))
            .Select(input => input.NodeId);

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
