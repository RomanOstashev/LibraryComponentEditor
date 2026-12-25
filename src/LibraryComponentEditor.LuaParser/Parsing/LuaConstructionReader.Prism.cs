using System.Collections.Generic;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private bool TryReadPrismArguments(ExpressionListFunctionArgumentSyntax arguments,
            out LuaNumber[] numbers, out int placementOffset, out PlacementArgument placement)
        {
            numbers = null;
            placementOffset = -1;
            placement = PlacementArgument.None;
            if (arguments.Expressions.Count < 2 || arguments.Expressions.Count > 3
                || !(arguments.Expressions[0] is TableConstructorExpressionSyntax list)
                || list.Fields.Count < 3 || list.Fields.Count > LuaPrimitiveSignatures.MaxPrismVertices
                || IsShadowedStdlGlobal("Point2D") || !TryReadNumber(arguments.Expressions[1], out var height))
                return UnsupportedPrism();

            // Height precedes coordinates in the model; STDL's table remains
            // the first call argument. Keep exact source spans for all numbers.
            var values = new List<LuaNumber> { height };
            foreach (var field in list.Fields)
            {
                if (!(field is UnkeyedTableFieldSyntax item)
                    || !TryReadSimpleCall(item.Value, out string name, out var point)
                    || name != "Point2D" || point.Expressions.Count != 2
                    || !TryReadNumbers(point, 2, out var coordinates))
                    return UnsupportedPrism();
                values.AddRange(coordinates);
            }
            if (arguments.Expressions.Count == 3)
            {
                if (!TryReadPrimitivePlacement(arguments.Expressions[2], out var origin, out placement))
                    return UnsupportedPrism();
                values.AddRange(origin);
            }
            else
                placementOffset = arguments.Expressions[1].Span.End;
            numbers = values.ToArray();
            return true;
        }

        private bool UnsupportedPrism()
        {
            WarnUnsupportedSolid("Призма: используйте явный список из 3–256 точек Point2D, высоту и поддерживаемую систему координат STDL.");
            return false;
        }
    }
}
