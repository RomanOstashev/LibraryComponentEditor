using System;
using System.Collections.Generic;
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

            return expression is MethodCallExpressionSyntax method
                && TryReadBody(method.Expression, out input)
                && TryReadTransform(method, out operation, out numbers);
        }

        private bool TryReadInlineTransforms(LocalVariableDeclarationStatementSyntax local, string name, ExpressionSyntax expression)
        {
            var steps = new Stack<(MethodCallExpressionSyntax Call, string Operation, LuaNumber[] Numbers)>();
            while (expression is MethodCallExpressionSyntax call && TryReadTransform(call, out string op, out var args))
            {
                steps.Push((call, op, args));
                expression = call.Expression;
            }

            if (steps.Count == 0)
                return false;

            string operation;
            int[] inputs;
            LuaNumber[] numbers;
            int placementOffset = -1, prismTableOffset = -1, prismTableLength = 0;
            var placement = PlacementArgument.None;
            ConstructionOutput output = ConstructionOutput.Solid;
            if (TryReadPlacementClone(expression, out int basisOriginal))
            {
                operation = LuaPrimitiveSignatures.CloneOperation;
                inputs = new[] { basisOriginal };
                numbers = Array.Empty<LuaNumber>();
                output = ConstructionOutput.Auxiliary;
            }
            else if (TryReadPlacementArguments(expression, out numbers))
            {
                operation = LuaPrimitiveSignatures.PlacementOperation;
                inputs = Dependencies(numbers);
                output = ConstructionOutput.Auxiliary;
            }
            else if (TryReadClone(expression, out int original))
            {
                operation = LuaPrimitiveSignatures.CloneOperation;
                inputs = new[] { original };
                numbers = Array.Empty<LuaNumber>();
            }
            else
            {
                if (!TryReadSimpleCall(expression, out operation, out var arguments)
                    || !TryReadPrimitiveArguments(operation, arguments, out numbers, out placementOffset, out placement))
                    return false;
                inputs = PrimitiveDependencies(numbers, placement);
                if (operation == LuaPrimitiveSignatures.PrismOperation)
                {
                    prismTableOffset = arguments.Expressions[0].Span.Start;
                    prismTableLength = arguments.Expressions[0].Span.Length;
                }
            }

            if (output == ConstructionOutput.Auxiliary && steps.Any(step => !LuaPrimitiveSignatures.IsBasisTransform(step.Operation)))
                return false;

            int previous = AppendConstruction(new LuaConstruction(name, operation, output, local.Span.Start,
                expression.Span.End - local.Span.Start, inputs, numbers, placementOffset: placementOffset,
                comments: GetInternalComments(expression), parameterScopeOffset: _parameterScopeOffset,
                primitiveCallOffset: LuaPrimitiveSignatures.HasEditablePlacement(operation) ? expression.Span.Start : -1,
                prismTableOffset: prismTableOffset, prismTableLength: prismTableLength,
                placementReference: placement.Reference, placementArgumentOffset: placement.Offset, placementArgumentLength: placement.Length,
                visiblePlacements: LuaPrimitiveSignatures.SupportsNamedPlacement(operation) ? VisiblePlacementBindings() : null));
            int ordinal = 0;
            foreach (var step in steps)
            {
                int start = step.Call.Expression.Span.End;
                int index = AppendConstruction(new LuaConstruction(LuaPrimitiveSignatures.InlineActionName(name, step.Operation, ++ordinal),
                    step.Operation, output, start, step.Call.Span.End - start,
                    new[] { previous }.Concat(Dependencies(step.Numbers)).ToArray(), step.Numbers, consumesInputs: output == ConstructionOutput.Solid,
                    comments: GetInternalComments(step.Call, start),
                    parameterScopeOffset: _parameterScopeOffset, solidName: name, inlineOrdinal: ordinal,
                    declarationStart: local.Span.Start));
                previous = index;
            }
            Bind(name, previous);
            return true;
        }

        private bool TryReadTransform(MethodCallExpressionSyntax method, out string operation, out LuaNumber[] numbers)
        {
            operation = method.Identifier.ValueText;
            numbers = null;
            if (!(method.Argument is ExpressionListFunctionArgumentSyntax args))
                return false;
            if (operation == LuaPrimitiveSignatures.ShiftOperation)
            {
                return args.Expressions.Count == 3 && TryReadNumbers(args, 3, out numbers)
                    || args.Expressions.Count == 1 && TryReadTriple(args.Expressions[0], "Vector3D", out numbers);
            }
            if (operation == LuaPrimitiveSignatures.ScaleOperation && args.Expressions.Count == 4
                && TryReadTriple(args.Expressions[0], "Point3D", out var fixedPoint)
                && TryReadNumber(args.Expressions[1], out var sx) && TryReadNumber(args.Expressions[2], out var sy)
                && TryReadNumber(args.Expressions[3], out var sz))
            {
                numbers = fixedPoint.Concat(new[] { sx, sy, sz }).ToArray();
                return true;
            }
            if (operation == LuaPrimitiveSignatures.RotateOperation && args.Expressions.Count == 2
                && TryReadCall(args.Expressions[0], "Axis3D", 2, out var axis)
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
