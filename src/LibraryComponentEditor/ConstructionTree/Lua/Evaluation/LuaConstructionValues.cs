using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    // The snapshot evaluates known arguments without executing or rewriting the script.
    internal sealed partial class LuaConstructionValues
    {
        private readonly LuaAnalysis _analysis;
        private readonly StyleParameterValues _parameters;
        private readonly IReadOnlyDictionary<(string Group, string Name), double> _trials;
        private readonly Argument[][] _values;
        private readonly SolidRecipe[] _recipes;
        private readonly double[][] _placements;
        private int _evaluatedPlacements;
        private int _evaluatedRecipes;

        internal LuaConstructionValues(LuaAnalysis analysis, StyleParameterValues parameters,
            IReadOnlyDictionary<(string Group, string Name), double> trials = null)
        {
            _analysis = analysis;
            _parameters = parameters;
            _trials = trials;
            _values = new Argument[analysis.Constructions.Length][];
            _recipes = new SolidRecipe[_values.Length];
            _placements = new double[_values.Length][];
            for (int i = 0; i < _values.Length; i++)
            {
                var entry = analysis.Constructions[i];
                var arguments = _values[i] = entry.Numbers.Select(Resolve).ToArray();
                if (FormulaDiagnostic == null && entry.Numbers.Any(number => number.IsFormula))
                    FormulaDiagnostic = arguments.Select(argument => argument.Error).FirstOrDefault(error => error != null)
                        ?? CheckPrimitive(i);

                // STDL also uses text and enumerations in Lua. Only a numeric consumer needs a diagnostic.
                if (Diagnostic == null && (entry.Output == ConstructionOutput.Solid
                    || entry.Numbers.Any(argument => argument.ToRadians)))
                    Diagnostic = arguments.Select(argument => argument.Error).FirstOrDefault(error => error != null);
            }
        }

        internal string Diagnostic { get; }
        internal string FormulaDiagnostic { get; }

        internal double[] GetValues(int index)
        {
            var values = _values[index];
            return values.All(argument => argument.Value.HasValue)
                ? values.Select(argument => argument.Value.Value).ToArray() : null;
        }

        internal double[] GetPrimitive(int index)
        {
            var values = _values[index];
            if (values.Any(argument => !argument.Value.HasValue || argument.Unit == Unit.Degrees || argument.Unit == Unit.Radians))
                return null;

            var entry = _analysis.Constructions[index];
            int dimensions = entry.DimensionCount;
            var sizes = PaddedPrimitiveValues(index, dimensions);
            if (sizes == null || sizes.Where((value, i) => LuaPrimitiveSignatures.IsPositiveDimension(entry.Operation, i, dimensions)).Any(value => value <= 0))
                return null;
            if (entry.PlacementReference >= 0)
            {
                var placement = GetPlacement(entry.PlacementReference);
                if (placement == null || !PlacementBasis.PreservesPrimitive(entry.Operation, sizes, placement))
                    return null;
                Array.Copy(placement, 0, sizes, dimensions, 3);
            }
            else if (entry.Operation == LuaPrimitiveSignatures.PrismOperation && !PrismPolygon.TryCreate(sizes, out _, out _))
                return null;
            return sizes;
        }

        // A missing optional Placement3D means zero origin, for fixed and
        // variable-length primitives alike. Validation and recipes use one layout.
        private double[] PaddedPrimitiveValues(int index, int dimensions)
        {
            var values = GetValues(index);
            if (values != null)
                Array.Resize(ref values, dimensions + 3);
            return values;
        }

        // Like recipes, frames are evaluated once in declaration order. A long
        // mutable chain must not repeatedly walk its prefixes or consume the call stack.
        internal double[] GetPlacement(int index)
        {
            while (_evaluatedPlacements <= index)
            {
                _placements[_evaluatedPlacements] = BuildPlacement(_evaluatedPlacements);
                _evaluatedPlacements++;
            }
            return _placements[index] == null ? null : (double[])_placements[index].Clone();
        }

        private double[] BuildPlacement(int index)
        {
            var entry = _analysis.Constructions[index];
            if (entry.Output != ConstructionOutput.Auxiliary)
                return null;
            if (LuaPrimitiveSignatures.IsBasisTransform(entry.Operation) || entry.Operation == LuaPrimitiveSignatures.CloneOperation)
                return PlacementBasis.Transform(_placements[entry.Inputs[0]], entry.Operation,
                    entry.Operation == LuaPrimitiveSignatures.CloneOperation ? Array.Empty<double>() : GetTransform(index));
            if (entry.Operation != LuaPrimitiveSignatures.PlacementOperation)
                return null;
            var args = _values[index];
            if (args.Length != PlacementBasis.ValueCount || args.Take(3).Any(arg => arg.Unit == Unit.Degrees || arg.Unit == Unit.Radians)
                || args.Skip(3).Any(arg => arg.Unit != Unit.Number))
                return null;
            var values = GetValues(index);
            return PlacementBasis.IsValid(values) ? values : null;
        }

        private double[] GetTransformFrame(LuaConstruction entry) =>
            entry.PlacementReference < 0 ? null : GetPlacement(entry.PlacementReference);

        internal double[] GetTransform(int index)
        {
            var entry = _analysis.Constructions[index];
            string operation = entry.Operation;
            if (operation == LuaPrimitiveSignatures.TransformOperation)
                return GetTransformFrame(entry) != null ? Array.Empty<double>() : null;
            var arguments = _values[index];
            if (arguments.Length != LuaPrimitiveSignatures.TransformCount(operation))
                return null;
            var numbers = GetValues(index);
            if (numbers == null || !numbers.All(NumericValue.IsFinite))
                return null;

            if (operation == LuaPrimitiveSignatures.TangentEdgesOperation)
                return arguments[0].Unit == Unit.Number && LuaPrimitiveSignatures.IsTangentVisibilityValue(numbers[0]) ? numbers : null;
            if (operation == LuaPrimitiveSignatures.ShiftOperation)
                return arguments.All(argument => argument.Unit == Unit.Number || argument.Unit == Unit.Millimeters) ? numbers : null;
            if (operation == LuaPrimitiveSignatures.ScaleOperation)
                return arguments.Take(3).All(argument => argument.Unit == Unit.Number || argument.Unit == Unit.Millimeters)
                    && arguments.Skip(3).All(argument => argument.Unit == Unit.Number) && numbers.Skip(3).All(value => value > 0) ? numbers : null;
            if (operation != LuaPrimitiveSignatures.RotateOperation
                || arguments.Take(3).Any(argument => argument.Unit == Unit.Degrees || argument.Unit == Unit.Radians)
                || arguments.Skip(3).Take(3).Any(argument => argument.Unit != Unit.Number)
                || !numbers.Skip(3).Take(3).Any(value => value != 0)
                || arguments[6].Unit == Unit.Radians || arguments[6].Unit == Unit.Millimeters)
                return null;
            return numbers;
        }

        internal SolidRecipe GetSolid(int index)
        {
            while (_evaluatedRecipes <= index)
            {
                _recipes[_evaluatedRecipes] = BuildSolid(_evaluatedRecipes);
                _evaluatedRecipes++;
            }
            return _recipes[index];
        }

        private SolidRecipe BuildSolid(int index)
        {
            var entry = _analysis.Constructions[index];
            SolidRecipe recipe = null;
            if (entry.Output != ConstructionOutput.Solid)
                return null;
            if (LuaPrimitiveSignatures.HasEditablePlacement(entry.Operation))
            {
                var values = GetPrimitive(index);
                if (values != null)
                    recipe = new SolidRecipe(entry.Operation, values, Array.Empty<(string, double[])>(),
                        placement: entry.PlacementReference >= 0 ? GetPlacement(entry.PlacementReference) : null);
            }
            else if (LuaPrimitiveSignatures.IsBoolean(entry.Operation))
            {
                var inputs = entry.Inputs.Select(input => _recipes[input]).ToArray();
                if (LuaPrimitiveSignatures.ValidBooleanCount(entry.Operation, inputs.Length) && inputs.All(input => input != null))
                    recipe = new SolidRecipe(entry.Operation, Array.Empty<double>(), Array.Empty<(string, double[])>(), inputs);
            }
            else if (LuaPrimitiveSignatures.IsTransform(entry.Operation) || entry.Operation == LuaPrimitiveSignatures.CloneOperation)
            {
                var input = _recipes[entry.Inputs[0]];
                var values = entry.Operation == LuaPrimitiveSignatures.CloneOperation ? Array.Empty<double>()
                    : entry.Operation == LuaPrimitiveSignatures.TransformOperation
                        ? GetTransformFrame(entry) : GetTransform(index);
                if (input != null && values != null)
                    recipe = entry.Operation == LuaPrimitiveSignatures.CloneOperation ? input :
                        new SolidRecipe(input.Operation, input.Values,
                            input.Steps.Append((entry.Operation, values)).ToArray(), input.Operands, input.Placement);
            }
            return recipe;
        }

        internal string CheckPrimitive(int index)
        {
            var entry = _analysis.Constructions[index];
            if (entry.IsBasis)
                return GetPlacement(index) == null ? $"Система координат «{entry.Name}»: проверьте начало и ненулевые непараллельные векторы X и Z." : null;
            if (entry.Operation == LuaPrimitiveSignatures.TransformOperation)
                return GetTransform(index) == null ? $"Система координат преобразования «{entry.Name}» недопустима." : null;
            if (entry.PlacementReference >= 0)
            {
                if (GetPlacement(entry.PlacementReference) == null)
                    return $"Система координат тела «{entry.Name}» недопустима.";
                if (GetPrimitive(index) == null)
                    return $"Размеры или положение тела «{entry.Name}» приводят к вырождению геометрии.";
            }
            if (LuaPrimitiveSignatures.IsTransform(entry.Operation) && GetTransform(index) == null)
                return entry.Operation == LuaPrimitiveSignatures.ScaleOperation
                    ? $"Построение «{entry.Name}»: коэффициенты масштаба должны быть положительными безразмерными числами."
                    : $"Проверьте величины и направление оси построения «{entry.Name}».";
            int dimensions = entry.DimensionCount;
            if (dimensions == 0)
                return null;
            var values = _values[index];
            if (values.Any(argument => argument.Unit == Unit.Degrees || argument.Unit == Unit.Radians))
                return $"Для размеров и координат построения «{entry.Name}» нужна длина в миллиметрах.";
            if (entry.Numbers.Any(argument => argument.IsFormula || argument.ParameterReference >= 0 || argument.Dependency >= 0)
                && values.Where((argument, i) => LuaPrimitiveSignatures.IsPositiveDimension(entry.Operation, i, dimensions)).Any(argument => argument.Value <= 0))
                return $"Размеры построения «{entry.Name}» должны быть больше нуля.";
            if (entry.Operation == LuaPrimitiveSignatures.PrismOperation && PaddedPrimitiveValues(index, dimensions) is double[] prismValues)
            {
                if (!PrismPolygon.TryCreate(prismValues, out _, out string error))
                    return error;
            }
            return null;
        }

        private Argument Resolve(LuaNumber number)
        {
            if (number.IsFormula)
                return ResolveFormula(number);
            if (number.Unresolved != null)
                return new Argument(HasCycle(number.Unresolved, new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal), 0)
                    ? $"Циклическая ссылка «{number.Unresolved}»." : $"Ссылка «{number.Unresolved}» не разрешена. Проверьте имя и порядок объявления.");

            Argument argument;
            if (number.Dependency >= 0)
                argument = _values[number.Dependency][0];
            else if (number.ParameterReference >= 0)
                argument = ResolveParameter(_analysis.ParameterReferences[number.ParameterReference]);
            else
                argument = number.IntegerValue.HasValue ? ExactIntegerArgument(number.IntegerValue.Value, Unit.Number)
                    : new Argument(number.Value, Unit.Number);

            if (!number.ToRadians || !argument.Value.HasValue)
                return argument;
            if (argument.Unit == Unit.Degrees || argument.Unit == Unit.Number)
                return new Argument(argument.Value.Value * (Math.PI / 180), Unit.Radians);

            return new Argument("math.rad ожидает угол в градусах.");
        }

        private Argument ResolveParameter(LuaParameterReference reference)
        {
            if (_parameters == null)
                return default;
            if (!_parameters.TryGet(reference.Group.Name, reference.Parameter.Name, out double value, out string type,
                out string error))
                return new Argument(error);

            if (_trials != null && _trials.TryGetValue((reference.Group.Name, reference.Parameter.Name), out double trial))
                value = trial;

            Unit unit = type == "Angle" ? Unit.Degrees : type == "Length" ? Unit.Millimeters : Unit.Number;
            return type == "Integer" && NumericValue.TryGetExactInteger(value, out long integer)
                ? ExactIntegerArgument(integer, unit) : new Argument(value, unit);
        }

        private enum Unit
        {
            Number,
            Millimeters,
            Degrees,
            Radians
        }

        private readonly struct Argument
        {
            internal Argument(double value, Unit unit, long? integer = null)
            {
                Value = value;
                Integer = integer;
                Unit = unit;
                Error = null;
            }

            internal Argument(string error)
            {
                Value = null;
                Integer = null;
                Unit = Unit.Number;
                Error = error;
            }

            internal double? Value { get; }
            internal long? Integer { get; }
            internal Unit Unit { get; }
            internal string Error { get; }
        }
    }
}
