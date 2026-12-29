using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionValues
    {
        private Argument ResolveFormula(LuaNumber number)
        {
            if (number.Operation == "pi")
                return new Argument(Math.PI, Unit.Number);

            var values = number.Operands.Select(Resolve).ToArray();
            foreach (var argument in values)
                if (!argument.Value.HasValue)
                    return argument;

            var units = values.Select(value => value.Unit).Where(unit => unit != Unit.Number).Distinct().ToArray();
            if (units.Length > 1)
                return new Argument("В формуле смешаны несовместимые единицы измерения.");
            Unit resultUnit = units.FirstOrDefault();
            if (number.Operation == "()")
                return values[0];
            if (number.Operation == "min" || number.Operation == "max")
            {
                // Lua min/max returns an original argument, with its numeric subtype.
                var selected = values[0];
                foreach (var candidate in values.Skip(1))
                    if (number.Operation == "min" ? candidate.Value.Value < selected.Value.Value
                        : candidate.Value.Value > selected.Value.Value)
                        selected = candidate;
                return new Argument(selected.Value.Value, resultUnit, selected.Integer);
            }
            if (values.All(value => value.Integer.HasValue) &&
                TryResolveIntegerFormula(number.Operation, values, resultUnit, out var integer))
                return integer;

            double left = values[0].Value.Value;
            double right = values.Length > 1 ? values[1].Value.Value : 0;
            double result;
            switch (number.Operation)
            {
                case "neg": result = -left; break;
                case "+": result = left + right; break;
                case "-": result = left - right; break;
                case "*": result = left * right; break;
                case "/":
                case "//":
                case "%":
                    if (right == 0)
                        return new Argument("Деление на ноль в формуле.");
                    if (number.Operation != "%" && values[0].Unit == values[1].Unit)
                        resultUnit = Unit.Number;
                    double quotient = left / right;
                    result = number.Operation == "/" ? quotient
                        : number.Operation == "//" ? Math.Floor(quotient) : LuaFloatRemainder(left, right);
                    break;
                case "^": result = Math.Pow(left, right); break;
                default: return new Argument("Операция формулы недоступна.");
            }

            return !NumericValue.IsFinite(result)
                ? new Argument("Результат формулы должен быть конечным числом.")
                : new Argument(result, resultUnit);
        }

        // Lua 5.4 uses fmod then adjusts the sign to match the divisor.
        // Reconstructing the remainder from a rounded quotient loses precision.
        private static double LuaFloatRemainder(double left, double right)
        {
            double remainder = left % right;
            return remainder != 0 && (remainder < 0) != (right < 0) ? remainder + right : remainder;
        }

        // Lua 5.4 integer operations wrap at 64 bits. A result which cannot
        // be represented exactly by the preview is diagnosed, never rounded.
        private static Argument ExactIntegerArgument(long integer, Unit unit)
        {
            double value = integer;
            return NumericValue.TryGetExactInteger(value, out long exact) && exact == integer
                ? new Argument(value, unit, integer)
                : new Argument("Целочисленная формула содержит значение, которое нельзя точно представить в 3D-предпросмотре.");
        }

        private static bool TryResolveIntegerFormula(string operation, Argument[] values, Unit unit, out Argument argument)
        {
            long left = values[0].Integer.Value;
            long right = values.Length > 1 ? values[1].Integer.Value : 0;
            long result;
            argument = default;
            switch (operation)
            {
                case "neg": result = unchecked(-left); break;
                case "+": result = unchecked(left + right); break;
                case "-": result = unchecked(left - right); break;
                case "*": result = unchecked(left * right); break;
                case "//":
                case "%":
                    if (right == 0)
                    {
                        argument = new Argument("Деление на ноль в формуле.");
                        return true;
                    }
                    // Lua floor division rounds toward negative infinity.
                    // Int64.MinValue / -1 wraps to MinValue and has zero remainder.
                    long quotient = left == long.MinValue && right == -1 ? long.MinValue : left / right;
                    long remainder = left == long.MinValue && right == -1 ? 0 : left % right;
                    if (remainder != 0 && (remainder < 0) != (right < 0))
                    {
                        quotient--;
                        remainder += right;
                    }
                    result = operation == "//" ? quotient : remainder;
                    if (operation == "//" && values[0].Unit == values[1].Unit)
                        unit = Unit.Number;
                    break;
                default: return false;
            }
            argument = ExactIntegerArgument(result, unit);
            return true;
        }

        // For diagnostics only. Forward references are never evaluated as Lua locals.
        private bool HasCycle(string name, HashSet<string> visiting, int depth)
        {
            if (depth > 64)
                return false;
            if (!visiting.Add(name))
                return true;
            try
            {
                foreach (var local in _analysis.Constructions.Where(node => node.Operation == "number" && node.Name == name))
                foreach (var leaf in local.Numbers[0].Leaves)
                {
                    string next = leaf.Unresolved ?? (leaf.Dependency >= 0 ? _analysis.Constructions[leaf.Dependency].Name : null);
                    if (next != null && HasCycle(next, visiting, depth + 1))
                        return true;
                }
                return false;
            }
            finally
            {
                visiting.Remove(name);
            }
        }
    }
}
