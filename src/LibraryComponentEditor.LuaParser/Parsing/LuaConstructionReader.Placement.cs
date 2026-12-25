using System;
using System.Linq;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private readonly struct PlacementArgument
        {
            internal PlacementArgument(int reference, int offset, int length)
            { Reference = reference; Offset = offset; Length = length; }
            internal static PlacementArgument None => new PlacementArgument(-1, -1, 0);
            internal int Reference { get; }
            internal int Offset { get; }
            internal int Length { get; }
        }

        private bool IsPlacement(int index) => _nodes[index].Output == ConstructionOutput.Auxiliary &&
            (_nodes[index].Operation == LuaPrimitiveSignatures.PlacementOperation ||
             LuaPrimitiveSignatures.IsTransform(_nodes[index].Operation) ||
             _nodes[index].Operation == LuaPrimitiveSignatures.CloneOperation);

        private bool TryReadPlacementClone(ExpressionSyntax expression, out int input)
        {
            input = -1;
            return expression is MethodCallExpressionSyntax call && call.Identifier.ValueText == LuaPrimitiveSignatures.CloneOperation &&
                call.Argument is ExpressionListFunctionArgumentSyntax args && args.Expressions.Count == 0 &&
                call.Expression is IdentifierNameSyntax name && _bindings.TryGetValue(name.Identifier.ValueText, out input) && IsPlacement(input);
        }

        private bool TryReadBasis(ExpressionSyntax expression, out LuaNumber[] numbers)
        {
            numbers = null;
            if (IsShadowedStdlGlobal(LuaPrimitiveSignatures.PlacementOperation) ||
                IsShadowedStdlGlobal("Point3D") || IsShadowedStdlGlobal("Vector3D"))
                return false;
            return TryReadPlacementArguments(expression, out numbers);
        }

        private bool TryReadPlacementArguments(ExpressionSyntax expression, out LuaNumber[] numbers)
        {
            numbers = null;
            if (!TryReadCall(expression, LuaPrimitiveSignatures.PlacementOperation, out var args)
                || args.Expressions.Count != 3 || !TryReadTriple(args.Expressions[0], "Point3D", out var origin)
                || !TryReadTriple(args.Expressions[1], "Vector3D", out var z)
                || !TryReadTriple(args.Expressions[2], "Vector3D", out var x))
                return false;
            numbers = origin.Concat(z).Concat(x).ToArray();
            return true;
        }

        private bool TryReadPrimitivePlacement(ExpressionSyntax expression, out LuaNumber[] origin, out PlacementArgument placement)
        {
            origin = Array.Empty<LuaNumber>();
            placement = PlacementArgument.None;
            if (expression is IdentifierNameSyntax name && _bindings.TryGetValue(name.Identifier.ValueText, out int reference)
                && IsPlacement(reference))
            {
                placement = new PlacementArgument(reference, expression.Span.Start, expression.Span.Length);
                return true;
            }
            if (!TryReadPlacement(expression, out origin))
            {
                if (expression is IdentifierNameSyntax)
                    WarnUnsupportedSolid("Ссылка на локальную систему координат не разрешена.");
                return false;
            }
            placement = new PlacementArgument(-1, expression.Span.Start, expression.Span.Length);
            return true;
        }

        private int[] VisiblePlacementBindings() => _bindings.Values
            .Where(IsPlacement).Distinct().ToArray();

        private static int[] PrimitiveDependencies(LuaNumber[] numbers, PlacementArgument placement) =>
            placement.Reference < 0 ? Dependencies(numbers) : Dependencies(numbers).Append(placement.Reference).Distinct().ToArray();
    }
}
