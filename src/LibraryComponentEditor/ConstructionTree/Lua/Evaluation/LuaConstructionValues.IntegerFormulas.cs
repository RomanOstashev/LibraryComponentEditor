namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionValues
    {
        // Lua 5.4 integer operations wrap at 64 bits. A result which cannot
        // be represented exactly by the preview is diagnosed, never rounded.
        private static Argument ExactIntegerArgument(long integer, Unit unit)
        {
            return NumericValue.TryConvertExactInteger(integer, out double value)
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
    }
}
