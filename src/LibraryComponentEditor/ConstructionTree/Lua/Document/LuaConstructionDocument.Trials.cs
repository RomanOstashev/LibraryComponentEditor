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
        internal string TrialRevalidationError { get; private set; }

        internal IEnumerable<StyleParameterOption> TrialOptions =>
            ParameterValues?.NumericOptions ?? System.Array.Empty<StyleParameterOption>();

        // A valid trial belongs to the source snapshot that validated it.
        // On a new valid snapshot, reject old invalid inputs and use defaults;
        // the UI keeps their text so the user can correct it.
        private void RevalidateTrials()
        {
            var previous = _trialInputs;
            _trialInputs = null;
            _trialValues = null;
            TrialRevalidationError = null;
            if (previous != null && !TrySetTrials(previous, out string error))
                TrialRevalidationError = error + " Показаны значения по умолчанию.";
        }

        internal bool TrySetTrials(IReadOnlyDictionary<(string Group, string Name), double> values, out string error)
        {
            error = null;
            if (values == null || values.Count == 0)
            {
                _trialInputs = null;
                _trialValues = null;
                TrialRevalidationError = null;
                return true;
            }

            var options = TrialOptions.ToDictionary(option => (option.Group, option.Name));
            if (values.Keys.Any(key => !options.ContainsKey(key)))
            {
                error = "Пробный параметр переименован, удалён или недоступен. Проверьте параметры шаблона.";
                return false;
            }
            foreach (var option in options.Values)
                if (values.TryGetValue((option.Group, option.Name), out double value)
                    && !ParameterValues.IsTrialValueValid(option, value))
                {
                    error = $"Пробное значение «{option.Path}» выходит за допустимый диапазон.";
                    return false;
                }

            var preview = new LuaConstructionValues(_snapshot.Analysis, _parameters, values);
            error = preview.FormulaDiagnostic ?? preview.Diagnostic;
            if (error == null && Model.Nodes.Any(node => node.Output == ConstructionOutput.Auxiliary
                && _snapshot.Values.GetPlacement(_snapshot.IndexOf(node.Id)) != null
                && preview.GetPlacement(_snapshot.IndexOf(node.Id)) == null))
                error = "Пробные значения задают недопустимую систему координат. Проверьте начало и направления осей.";

            if (error == null)
                foreach (var node in Model.ResultSolids)
                {
                    int index = _snapshot.IndexOf(node.Id);
                    var working = _snapshot.Values.GetSolid(index);
                    var proposed = preview.GetSolid(index);
                    if (working != null && (proposed == null || _preservesMesh?.Invoke(working, proposed) == false))
                    {
                        error = $"Пробные значения задают недопустимую геометрию тела «{node.Name}». Проверьте пробные значения.";
                        break;
                    }
                }

            if (error == null)
                foreach (var port in PortPlacements)
                    if (_snapshot.Values.GetPortPlacement(port, out _) != null && preview.GetPortPlacement(port, out error) == null)
                        break;

            if (error != null)
                return false;

            _trialInputs = values.ToDictionary(pair => pair.Key, pair => pair.Value);
            _trialValues = preview;
            TrialRevalidationError = null;
            return true;
        }
    }
}
