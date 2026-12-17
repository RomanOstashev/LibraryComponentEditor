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
            double left = values[0].Value.Value;
            double right = values.Length > 1 ? values[1].Value.Value : 0;
            double result;
            switch (number.Operation)
            {
                case "()": result = left; break;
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
                        : number.Operation == "//" ? Math.Floor(quotient) : left - Math.Floor(quotient) * right;
                    break;
                case "^": result = Math.Pow(left, right); break;
                case "min": result = values.Min(value => value.Value.Value); break;
                case "max": result = values.Max(value => value.Value.Value); break;
                default: return new Argument("Операция формулы недоступна.");
            }

            return double.IsNaN(result) || double.IsInfinity(result)
                ? new Argument("Результат формулы должен быть конечным числом.")
                : new Argument(result, resultUnit);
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
