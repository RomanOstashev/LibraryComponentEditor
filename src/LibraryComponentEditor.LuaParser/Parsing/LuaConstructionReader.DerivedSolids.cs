using System;
using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private bool TryReadDerivedSolid(ExpressionSyntax expression, out string operation, out int input, out LuaNumber[] numbers, out PlacementArgument basis)
        {
            operation = null;
            numbers = null;
            basis = PlacementArgument.None;
            input = -1;
            if (TryReadClone(expression, out input))
            {
                operation = LuaPrimitiveSignatures.CloneOperation;
                numbers = Array.Empty<LuaNumber>();
                return true;
            }

            return expression is MethodCallExpressionSyntax method
                && TryReadBody(method.Expression, out input)
                && TryReadTransform(method, out operation, out numbers, out basis);
        }

        private bool TryReadInlineTransforms(LocalVariableDeclarationStatementSyntax local, string name, ExpressionSyntax expression)
        {
            var steps = new Stack<(MethodCallExpressionSyntax Call, string Operation, LuaNumber[] Numbers, PlacementArgument Basis)>();
            while (expression is MethodCallExpressionSyntax call && TryReadTransform(call, out string op, out var args, out var basis))
            {
                steps.Push((call, op, args, basis));
                expression = call.Expression;
            }

            if (steps.Count == 0)
                return false;

            // A declaration can start with an already known body, not only
            // a constructor/Clone. The first call occupies the declaration;
            // subsequent calls use the same synthetic inline action layout.
            if (TryReadBody(expression, out int existing))
            {
                int previousBody = AppendTransformStep(local, name, steps.Pop(), existing, ConstructionOutput.Solid, 0);
                int terminal = AppendInlineSteps(local, name, steps, previousBody, ConstructionOutput.Solid);
                Bind(name, terminal);
                return true;
            }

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
                if (!TryReadSimpleCall(expression, out operation, out var arguments))
                    return false;
                if (LuaPrimitiveSignatures.IsBoolean(operation))
                {
                    if (!TryReadBooleanArguments(operation, arguments, out var operands))
                        return false;
                    int boolean = AppendBooleanDeclaration(local, name, operation, arguments, operands, expression.Span.End);
                    Bind(name, AppendInlineSteps(local, name, steps, boolean, ConstructionOutput.Solid));
                    return true;
                }
                if (!TryReadPrimitiveArguments(operation, arguments, out numbers, out placementOffset, out placement))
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
                visiblePlacements: output == ConstructionOutput.Solid ? VisiblePlacementBindings() : null));
            Bind(name, AppendInlineSteps(local, name, steps, previous, output));
            return true;
        }

        private int AppendInlineSteps(LocalVariableDeclarationStatementSyntax local, string name,
            IEnumerable<(MethodCallExpressionSyntax Call, string Operation, LuaNumber[] Numbers, PlacementArgument Basis)> steps,
            int previous, ConstructionOutput output)
        {
            int ordinal = 0;
            foreach (var step in steps)
                previous = AppendTransformStep(local, name, step, previous, output, ++ordinal);
            return previous;
        }

        private int AppendTransformStep(LocalVariableDeclarationStatementSyntax local, string name,
            (MethodCallExpressionSyntax Call, string Operation, LuaNumber[] Numbers, PlacementArgument Basis) step,
            int previous, ConstructionOutput output, int ordinal)
        {
            // Ordinal zero is a full declaration based on an existing body.
            // Every later transform occupies only its method-call suffix.
            int start = ordinal == 0 ? local.Span.Start : step.Call.Expression.Span.End;
            string nodeName = ordinal == 0 ? name : LuaPrimitiveSignatures.InlineActionName(name, step.Operation, ordinal);
            return AppendConstruction(new LuaConstruction(nodeName, step.Operation, output, start, step.Call.Span.End - start,
                new[] { previous }.Concat(PrimitiveDependencies(step.Numbers, step.Basis)).ToArray(), step.Numbers,
                consumesInputs: output == ConstructionOutput.Solid,
                comments: ordinal == 0 ? GetInternalComments(local, end: step.Call.Span.End) : GetInternalComments(step.Call, start),
                parameterScopeOffset: _parameterScopeOffset, solidName: name, inlineOrdinal: ordinal,
                declarationStart: local.Span.Start, placementReference: step.Basis.Reference,
                placementArgumentOffset: step.Basis.Offset, placementArgumentLength: step.Basis.Length,
                visiblePlacements: output == ConstructionOutput.Solid ? VisiblePlacementBindings() : null));
        }

        private bool TryReadTransform(MethodCallExpressionSyntax method, out string operation, out LuaNumber[] numbers, out PlacementArgument basis)
        {
            operation = method.Identifier.ValueText;
            numbers = null;
            basis = PlacementArgument.None;
            if (!(method.Argument is ExpressionListFunctionArgumentSyntax args))
                return false;
            if (operation == LuaPrimitiveSignatures.TangentEdgesOperation)
            {
                if (args.Expressions.Count != 1)
                    return false;
                var flag = args.Expressions[0];
                // Only an actual Lua boolean literal is supported. Numbers are
                // internal representation, not an accepted STDL argument.
                string literal = flag.ToString().Trim();
                if (literal != "true" && literal != "false")
                    return false;
                numbers = new[] { new LuaNumber(literal == "true" ? 1 : 0, flag.Span.Start, flag.Span.Length) };
                return true;
            }
            if (operation == LuaPrimitiveSignatures.TransformOperation)
            {
                if (args.Expressions.Count == 1 && args.Expressions[0] is MethodCallExpressionSyntax matrix
                    && matrix.Identifier.ValueText == "GetMatrix" && matrix.Argument is ExpressionListFunctionArgumentSyntax matrixArgs
                    && matrixArgs.Expressions.Count == 0 && matrix.Expression is IdentifierNameSyntax name
                    && _bindings.TryGetValue(name.Identifier.ValueText, out int reference) && IsPlacement(reference))
                {
                    basis = new PlacementArgument(reference, name.Span.Start, name.Span.Length);
                    numbers = Array.Empty<LuaNumber>();
                    return true;
                }
                return false;
            }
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
                && _style.TryRadians(args.Expressions[1], out var degrees) && CheckKnownTableCall("math", "rad") && TryReadNumber(degrees, out var angle))
            {
                numbers = point.Concat(direction).Concat(new[] { angle }).ToArray();
                return true;
            }
            return false;
        }

        private bool TryReadTangentEdgesStatement(StatementSyntax statement)
        {
            // Official STDL samples also call the flag as a standalone method
            // before AddSolid. The same lexical binding now denotes its next
            // version, just as a chained mutating action does.
            if (!(statement is ExpressionStatementSyntax command)
                || !(command.Expression is MethodCallExpressionSyntax call)
                || call.Identifier.ValueText != LuaPrimitiveSignatures.TangentEdgesOperation
                || !TryReadBody(call.Expression, out int input)
                || !TryReadTransform(call, out string operation, out var numbers, out _))
                return false;

            var body = _nodes[input];
            string prefix = body.SolidName + ":" + operation + ":statement:";
            int ordinal = _nodes.Count(node => node.Name.StartsWith(prefix, StringComparison.Ordinal)) + 1;
            var index = AppendConstruction(new LuaConstruction(prefix + ordinal, operation,
                ConstructionOutput.Solid, statement.Span.Start, statement.Span.Length,
                new[] { input }, numbers, consumesInputs: true, comments: GetInternalComments(statement),
                parameterScopeOffset: _parameterScopeOffset, solidName: body.SolidName,
                declarationStart: body.DeclarationStart, visiblePlacements: VisiblePlacementBindings()));
            Bind(body.SolidName, index);
            return true;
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
