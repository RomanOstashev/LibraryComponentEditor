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

        internal IEnumerable<StyleParameterOption> TrialOptions =>
            ParameterValues?.NumericOptions ?? System.Array.Empty<StyleParameterOption>();

        internal bool TrySetTrials(IReadOnlyDictionary<(string Group, string Name), double> values, out string error)
        {
            error = null;
            if (values == null || values.Count == 0)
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
            if (error == null && Model.Nodes.Any(node => node.Operation == LuaPrimitiveSignatures.PlacementOperation
                && _snapshot.Values.GetPlacement(_snapshot.IndexOf(node.Id)) != null
                && preview.GetPlacement(_snapshot.IndexOf(node.Id)) == null))
                error = "Пробные значения дают недопустимую систему координат.";

            if (error == null && Model.ResultSolids.Any(node =>
                _snapshot.Values.GetSolid(_snapshot.IndexOf(node.Id)) != null
                && preview.GetSolid(_snapshot.IndexOf(node.Id)) == null))
                error = "Пробные значения дают недопустимые размеры тела.";

            if (error == null)
                foreach (var port in PortPlacements)
                    if (_snapshot.Values.GetPortPlacement(port, out _) != null && preview.GetPortPlacement(port, out error) == null)
                        break;

            if (error != null)
                return false;

            _trialInputs = values;
            _trialValues = preview;
            return true;
        }
    }
}
