using System;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        private const int ZDirectionOffset = 3;
        private const int AxisComponentCount = 3;

        internal bool CanReversePortAxis(string text, string name) =>
            ReadReversiblePort(text, name, out _, out _) != null;

        internal Change PreparePortAxisReversal(string text, string name, out string error)
        {
            var before = ReadReversiblePort(text, name, out var port, out error);
            if (before == null)
                return null;

            // X remains fixed. Reversing Z also reverses the derived Y = Z × X,
            // preserving the right-handed basis without changing the origin or other Lua calls.
            string updated = LuaTextEdits.Apply(text, port.Numbers.Skip(ZDirectionOffset).Take(AxisComponentCount)
                .Select(number => (number.Start, number.Length, NegatePortAxisExpression(text, number))));
            var snapshot = AnalyzePortPlacementEdit(updated, name, "Не удалось проверить разворот порта.", out var after, out error);
            if (snapshot == null)
                return null;
            if (before.Where((value, i) => after[i] != (i >= ZDirectionOffset && i < ZDirectionOffset + AxisComponentCount ? -value : value)).Any())
            {
                error = "Разворот изменил остальные параметры размещения.";
                return null;
            }
            return new Change(updated, snapshot, name);
        }

        private double[] ReadReversiblePort(string text, string name, out LuaConstruction port, out string error)
        {
            if (!TryFindPortPlacement(text, name, out port, out error))
                return null;
            if (port == null)
            {
                error = "Сначала разместите порт.";
                return null;
            }
            return _snapshot.Values.GetPortPlacement(port, out error);
        }

        private static string NegatePortAxisExpression(string source, LuaNumber number)
        {
            string original = source.Substring(number.Start, number.Length);
            if (number.CanEditLiteral)
                return number.Value == 0 ? original : original.StartsWith("-", StringComparison.Ordinal)
                    ? original.Substring(1).TrimStart() : "-" + original;

            // Unwrap a prior negation only when the parser confirms its complete operand.
            // Retain parameter references and formula precedence instead of baking evaluated values into Lua.
            if (number.Operation == "neg" && number.Operands?.Length == 1
                && number.Operands[0].Operation == "()" && number.Operands[0].Operands?.Length == 1)
            {
                var inner = number.Operands[0].Operands[0];
                if (inner.Length > 0 && original == "-(" + source.Substring(inner.Start, inner.Length) + ")")
                    return source.Substring(inner.Start, inner.Length);
            }
            return "-(" + original + ")";
        }
    }
}
