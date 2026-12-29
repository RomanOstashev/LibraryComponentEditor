using System;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private bool TryReadPlacement(ExpressionSyntax expression, out LuaNumber[] origin)
        {
            origin = null;
            return TryReadCall(expression, LuaPrimitiveSignatures.PlacementOperation, 3, out var args)
                && IsAxis(args.Expressions[1], 0, 0, 1)
                && IsAxis(args.Expressions[2], 1, 0, 0)
                && TryReadTriple(args.Expressions[0], "Point3D", out origin);
        }

        private bool IsAxis(ExpressionSyntax expression, double x, double y, double z)
        {
            return TryReadTriple(expression, "Vector3D", out var axis)
                && axis.All(number => !number.IsFormula && number.Dependency < 0 && number.ParameterReference < 0)
                && axis[0].Value == x && axis[1].Value == y && axis[2].Value == z;
        }

        private bool TryReadTriple(ExpressionSyntax expression, string function, out LuaNumber[] numbers)
        {
            numbers = null;
            return TryReadCall(expression, function, 3, out var args) && TryReadNumbers(args, 3, out numbers);
        }

        private bool TryReadNumbers(ExpressionListFunctionArgumentSyntax args, int count, out LuaNumber[] numbers)
        {
            numbers = null;
            var values = new LuaNumber[count];
            for (int i = 0; i < values.Length; i++)
                if (!TryReadNumber(args.Expressions[i], out values[i]))
                    return false;

            numbers = values;
            return true;
        }

        private bool TryReadCall(ExpressionSyntax expression, string function, int argumentCount, out ExpressionListFunctionArgumentSyntax args)
        {
            args = null;
            if (!TryReadSimpleCall(expression, out string name, out var arguments)
                || name != function || arguments.Expressions.Count != argumentCount
                || IsShadowedStdlGlobal(function))
                return false;

            args = arguments;
            return true;
        }

        private bool TryReadSimpleCall(ExpressionSyntax expression, out string name, out ExpressionListFunctionArgumentSyntax args)
        {
            name = null;
            args = null;
            if (!(expression is FunctionCallExpressionSyntax call)
                || !(call.Expression is IdentifierNameSyntax callee)
                || !(call.Argument is ExpressionListFunctionArgumentSyntax arguments)
                || _locals.Contains(callee.Identifier.ValueText))
                return false;

            name = callee.Identifier.ValueText;
            args = arguments;
            return true;
        }

        private bool TryReadNumber(ExpressionSyntax expression, out LuaNumber number, int depth = 0, bool allowUnknown = false)
        {
            number = null;
            if (depth > 64)
                return false;
            if (expression is IdentifierNameSyntax name
                && _bindings.TryGetValue(name.Identifier.ValueText, out int dependency)
                && _nodes[dependency].Operation == "number")
            {
                number = DescribeNumber(expression, _nodes[dependency].Numbers[0].Value, dependency);
                return true;
            }

            if (_style.TryRead(expression, out int reference, out string method))
            {
                if (!CheckKnownTableCall("Style", method))
                    return false;
                number = DescribeNumber(expression, 0, parameterReference: reference);
                return true;
            }
            if (_style.TryRadians(expression, out var operandInDegrees) && !CheckKnownTableCall("math", "rad"))
                return false;
            if (operandInDegrees != null
                && TryReadNumber(operandInDegrees, out var degrees, depth + 1)
                && !degrees.ToRadians
                && (degrees.ParameterReference >= 0 || degrees.Dependency >= 0))
            {
                number = DescribeNumber(expression, 0, degrees.Dependency, degrees.ParameterReference, toRadians: true);
                return true;
            }

            bool negative = expression is UnaryExpressionSyntax minus && minus.Kind() == SyntaxKind.UnaryMinusExpression;
            var operand = negative ? ((UnaryExpressionSyntax)expression).Operand : expression;
            if (operand is LiteralExpressionSyntax literal && literal.Kind() == SyntaxKind.NumericalLiteralExpression)
            {
                var value = literal.Token.Value;
                if (value is long || value is ulong || value is double || value is int)
                {
                    double numeric = Convert.ToDouble(value);
                    if (!double.IsNaN(numeric) && !double.IsInfinity(numeric))
                    {
                        number = DescribeNumber(expression, negative ? -numeric : numeric);
                        return true;
                    }
                }
            }

            if (allowUnknown && expression is IdentifierNameSyntax unresolved)
            {
                number = DescribeNumber(expression, 0, unresolved: unresolved.Identifier.ValueText);
                return true;
            }
            return TryReadFormula(expression, depth, out number);
        }

        private static LuaNumber DescribeNumber(ExpressionSyntax expression, double value, int dependency = -1,
            int parameterReference = -1, bool toRadians = false, string operation = null,
            LuaNumber[] operands = null, string unresolved = null)
        {
            // Preserve comments inside an expression when editing arguments from the card.
            var span = expression.Span;
            bool canReplace = !GetInternalComments(expression).Any();
            return new LuaNumber(value, canReplace ? span.Start : -1, canReplace ? span.Length : 0,
                dependency, parameterReference, toRadians, operation, operands, unresolved);
        }

        private bool TryReadBody(ExpressionSyntax expression, out int body)
        {
            body = -1;
            if (!(expression is IdentifierNameSyntax name) || !_bindings.TryGetValue(name.Identifier.ValueText, out body)
                || _nodes[body].Output != ConstructionOutput.Solid)
                return false;
            if (!IsCurrentPhysicalBody(body))
                WarnUnsupportedSolid($"Тело «{name.Identifier.ValueText}» использовано по прежней ссылке после Shift/Rotate/Scale/Transform. Используйте актуальную ссылку или независимый Clone.");
            return true;
        }
    }
}
