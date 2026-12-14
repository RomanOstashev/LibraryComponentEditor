using System;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private static int PrimitiveArgumentCount(string operation)
        {
            switch (operation)
            {
                case "CreateBlock": return 3;
                case "CreateSphere": return 1;
                case "CreateRightCircularCylinder": return 2;
                default: return 0;
            }
        }

        private bool TryReadPlacement(ExpressionSyntax expression, out LuaNumber[] origin)
        {
            origin = null;
            return TryReadCall(expression, "Placement3D", out var args)
                && IsAxis(args.Expressions[1], 0, 0, 1)
                && IsAxis(args.Expressions[2], 1, 0, 0)
                && TryReadTriple(args.Expressions[0], "Point3D", out origin);
        }

        private bool IsAxis(ExpressionSyntax expression, double x, double y, double z)
        {
            return TryReadTriple(expression, "Vector3D", out var axis)
                && axis.All(number => number.Dependency < 0 && number.ParameterReference < 0)
                && axis[0].Value == x && axis[1].Value == y && axis[2].Value == z;
        }

        private bool TryReadTriple(ExpressionSyntax expression, string function, out LuaNumber[] numbers)
        {
            numbers = null;
            return TryReadCall(expression, function, out var args) && TryReadNumbers(args, 3, out numbers);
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

        private bool TryReadCall(ExpressionSyntax expression, string function, out ExpressionListFunctionArgumentSyntax args)
        {
            args = null;
            if (!TryReadSimpleCall(expression, out string name, out var arguments)
                || name != function || arguments.Expressions.Count != 3)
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

        private bool TryReadNumber(ExpressionSyntax expression, out LuaNumber number)
        {
            if (expression is IdentifierNameSyntax name
                && _bindings.TryGetValue(name.Identifier.ValueText, out int dependency)
                && _nodes[dependency].Operation == "number")
            {
                number = DescribeNumber(expression, _nodes[dependency].Numbers[0].Value, dependency);
                return true;
            }

            if (_style.TryRead(expression, out int reference))
            {
                number = DescribeNumber(expression, 0, parameterReference: reference);
                return true;
            }
            if (_style.TryRadians(expression, out var operandInDegrees)
                && TryReadNumber(operandInDegrees, out var degrees)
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

            number = null;
            return false;
        }

        private static LuaNumber DescribeNumber(ExpressionSyntax expression, double value, int dependency = -1,
            int parameterReference = -1, bool toRadians = false)
        {
            // Preserve comments inside an expression when editing arguments from the card.
            var span = expression.Span;
            bool canReplace = !GetInternalComments(expression).Any();
            return new LuaNumber(value, canReplace ? span.Start : -1, canReplace ? span.Length : 0,
                dependency, parameterReference, toRadians);
        }

        private bool TryReadBody(ExpressionSyntax expression, out int body)
        {
            body = -1;
            return expression is IdentifierNameSyntax name && _bindings.TryGetValue(name.Identifier.ValueText, out body)
                && _nodes[body].Output == ConstructionOutput.Solid;
        }
    }
}
