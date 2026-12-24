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
