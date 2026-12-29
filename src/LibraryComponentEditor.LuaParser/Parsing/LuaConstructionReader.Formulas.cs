using System;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private bool TryReadFormula(ExpressionSyntax source, int depth, out LuaNumber formula)
        {
            formula = null;
            string operation;
            ExpressionSyntax[] operands;
            if (source is ParenthesizedExpressionSyntax parenthesized)
            {
                operation = "()";
                operands = new[] { parenthesized.Expression };
            }
            else if (source is UnaryExpressionSyntax unary && unary.Kind() == SyntaxKind.UnaryMinusExpression)
            {
                operation = "neg";
                operands = new[] { unary.Operand };
            }
            else if (source is BinaryExpressionSyntax binary && IsArithmetic(binary.OperatorToken.Text))
            {
                operation = binary.OperatorToken.Text;
                operands = new[] { binary.Left, binary.Right };
            }
            else if (_style.IsPi(source))
            {
                operation = "pi";
                operands = Array.Empty<ExpressionSyntax>();
            }
            else if (!_style.TryMinMax(source, out operation, out operands))
            {
                return false;
            }

            if ((operation == "pi" || operation == "min" || operation == "max")
                && !CheckKnownTableCall("math", operation))
                return false;
            var values = new LuaNumber[operands.Length];
            for (int i = 0; i < values.Length; i++)
                if (!TryReadNumber(operands[i], out values[i], depth + 1, allowUnknown: true))
                    return false;
            formula = DescribeNumber(source, 0, operation: operation, operands: values);
            return true;
        }

        private static bool IsArithmetic(string operation) =>
            operation == "+" || operation == "-" || operation == "*" || operation == "/"
            || operation == "//" || operation == "%" || operation == "^";
    }
}
