using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        private IReadOnlyDictionary<(string Group, string Name), double> _trialInputs;
        private LuaConstructionValues _trialValues;
        internal bool TrialActive => _trialValues != null;

        internal IEnumerable<StyleParameterOption> TrialOptions
        {
            get
            {
                var used = new HashSet<(string Group, string Name)>();
                var visited = new HashSet<int>();
                var entries = _snapshot.Analysis.Constructions;
                foreach (var solid in entries.Where(entry => entry.Output == ConstructionOutput.Solid))
                    CollectParameters(solid, entries, visited, used);

                return ParameterValues?.LengthOptions.Where(option => used.Contains((option.Group, option.Name)))
                    ?? Enumerable.Empty<StyleParameterOption>();
            }
        }

        private void CollectParameters(LuaConstruction entry, LuaConstruction[] entries, HashSet<int> visited,
            HashSet<(string Group, string Name)> used)
        {
            foreach (var argument in entry.Numbers.SelectMany(number => number.Leaves))
            {
                if (argument.ParameterReference >= 0)
                {
                    var reference = _snapshot.Analysis.ParameterReferences[argument.ParameterReference];
                    used.Add((reference.Group.Name, reference.Parameter.Name));
                }
                if (argument.Dependency >= 0 && visited.Add(argument.Dependency))
                    CollectParameters(entries[argument.Dependency], entries, visited, used);
            }
        }

        internal bool TrySetTrials(IReadOnlyDictionary<(string Group, string Name), double> values, out string error)
        {
            error = null;
            if (values == null)
            {
                _trialInputs = null;
                _trialValues = null;
                return true;
            }

            foreach (var option in TrialOptions)
                if (values.TryGetValue((option.Group, option.Name), out double value)
                    && !ParameterValues.IsTrialValueValid(option, value))
                {
                    error = $"Пробное значение «{option.Path}» выходит за допустимый диапазон.";
                    return false;
                }

            var preview = new LuaConstructionValues(_snapshot.Analysis, _parameters, values);
            error = preview.FormulaDiagnostic ?? preview.Diagnostic;
            if (error == null && Model.ResultSolids.Any(node =>
                IsBlock(_snapshot.EntryFor(node.Id)) && _snapshot.Values.GetBlock(_snapshot.IndexOf(node.Id)) != null
                && preview.GetBlock(_snapshot.IndexOf(node.Id)) == null))
                error = "Пробные значения дают недопустимые размеры тела.";

            if (error != null)
                return false;

            _trialInputs = values;
            _trialValues = preview;
            return true;
        }
    }
}
