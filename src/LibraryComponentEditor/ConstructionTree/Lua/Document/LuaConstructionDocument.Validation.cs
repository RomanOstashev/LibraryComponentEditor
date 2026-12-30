using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        // Compare the published construction names independently of evaluation order,
        // retaining their multiplicity instead of collapsing duplicate names into a set.
        private static bool MatchesPublishedResults(LuaConstructionSnapshot candidate, IEnumerable<string> expectedNames) =>
            expectedNames.OrderBy(name => name, StringComparer.Ordinal).SequenceEqual(
                candidate.Model.ResultSolids.Select(node => node.Name).OrderBy(name => name, StringComparer.Ordinal));

        // A shared frame may feed another frame (Clone or transform) or a
        // primitive. Keep all previously resolved consumers valid, even if a
        // copy has no solid attached. A basis edit can add an auxiliary node
        // but cannot remove an existing construction.
        private bool PreservesBasisConsumers(LuaConstructionSnapshot candidate, ref string error)
        {
            bool IsConsumer(LuaConstruction entry) => entry.IsBasis || entry.PlacementReference >= 0;
            double[] Resolve(LuaConstructionSnapshot snapshot, int index) =>
                snapshot.Analysis.Constructions[index].IsBasis
                    ? snapshot.Values.GetPlacement(index) : snapshot.Analysis.Constructions[index].Operation == LuaPrimitiveSignatures.TransformOperation
                        ? snapshot.Values.GetTransform(index) : snapshot.Values.GetPrimitive(index);
            var remaining = candidate.Analysis.Constructions.Select((entry, index) => (entry, index))
                .Where(item => IsConsumer(item.entry)).GroupBy(item => (item.entry.Name, item.entry.Operation))
                .ToDictionary(group => group.Key, group => new Queue<int>(group.Select(item => item.index)));

            for (int i = 0; i < _snapshot.Analysis.Constructions.Length; i++)
            {
                var old = _snapshot.Analysis.Constructions[i];
                if (!IsConsumer(old))
                    continue;
                if (!remaining.TryGetValue((old.Name, old.Operation), out var matches) || matches.Count == 0)
                    return false;
                int next = matches.Dequeue();
                if (Resolve(_snapshot, i) == null || Resolve(candidate, next) != null)
                    continue;
                error = old.IsBasis
                    ? $"Изменение приводит к недопустимой системе координат «{old.Name}»."
                    : $"Система координат не изменена: геометрия тела «{old.Name}» станет недопустимой. Проверьте начало и направления осей.";
                return false;
            }
            return !remaining.Values.SelectMany(indices => indices)
                .Any(index => candidate.Analysis.Constructions[index].PlacementReference >= 0);
        }

        private static bool HasValidEditArguments(double[] values, StyleParameterOption[] bindings, int expectedCount) =>
            values.Length == expectedCount && bindings.Length == values.Length && values.All(NumericValue.IsFinite);

        // Both primitive and derived edits must round-trip through the parser before committing.
        private LuaConstructionSnapshot AnalyzeEditedConstruction(string text, string name, string operation,
            out int index, ref string error, string missingConstructionError = null)
        {
            index = -1;
            if (text == null)
                return null;

            var analysis = _parser.Analyze(text);
            index = Array.FindIndex(analysis.Constructions, entry => entry.Name == name && entry.Operation == operation);
            if (analysis.ModelingDiagnostic != null || index < 0)
            {
                error = analysis.ModelingDiagnostic ?? missingConstructionError ?? error;
                return null;
            }

            var snapshot = CreateSnapshot(analysis);
            if (snapshot.Values.FormulaDiagnostic != null)
            {
                error = snapshot.Values.FormulaDiagnostic;
                return null;
            }
            return snapshot;
        }

        private static bool MatchesEditedArguments(LuaAnalysis analysis, int index, double[] requested, double[] actual,
            StyleParameterOption[] bindings, string[] formulas) =>
            actual != null && actual.Length == requested.Length
                && !requested.Where((value, i) => formulas?[i] == null && value != actual[i]).Any()
                && MatchesParameterBindings(analysis, index, bindings);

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
    }
}
