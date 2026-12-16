using System;
using System.Linq;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private bool TryReadDerivedSolid(ExpressionSyntax expression, out string operation, out int input, out LuaNumber[] numbers)
        {
            operation = null;
            numbers = null;
            input = -1;
            if (TryReadClone(expression, out input))
            {
                operation = LuaPrimitiveSignatures.CloneOperation;
                numbers = Array.Empty<LuaNumber>();
                return true;
            }

            if (!(expression is MethodCallExpressionSyntax method)
                || !(method.Argument is ExpressionListFunctionArgumentSyntax args)
                || (!TryReadClone(method.Expression, out input) && !TryReadBody(method.Expression, out input)))
                return false;

            operation = method.Identifier.ValueText;
            if (operation == LuaPrimitiveSignatures.ShiftOperation)
            {
                return args.Expressions.Count == 3 && TryReadNumbers(args, 3, out numbers)
                    || args.Expressions.Count == 1 && TryReadTriple(args.Expressions[0], "Vector3D", out numbers);
            }
            if (operation == LuaPrimitiveSignatures.RotateOperation && args.Expressions.Count == 2
                && TryReadSimpleCall(args.Expressions[0], out string constructor, out var axis)
                && constructor == "Axis3D" && axis.Expressions.Count == 2
                && TryReadTriple(axis.Expressions[0], "Point3D", out var point)
                && TryReadTriple(axis.Expressions[1], "Vector3D", out var direction)
                && _style.TryRadians(args.Expressions[1], out var degrees) && TryReadNumber(degrees, out var angle))
            {
                numbers = point.Concat(direction).Concat(new[] { angle }).ToArray();
                return true;
            }
            return false;
        }

        private bool TryReadClone(ExpressionSyntax expression, out int input)
        {
            input = -1;
            return expression is MethodCallExpressionSyntax call
                && call.Identifier.ValueText == LuaPrimitiveSignatures.CloneOperation
                && call.Argument is ExpressionListFunctionArgumentSyntax args && args.Expressions.Count == 0
                && TryReadBody(call.Expression, out input);
        }
    }
}
