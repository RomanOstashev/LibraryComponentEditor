using System;
using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private readonly List<LuaConstruction> _portPlacements = new List<LuaConstruction>();
        private readonly HashSet<int> _placementAccesses = new HashSet<int>();

        private bool TryReadPortPlacement(StatementSyntax statement)
        {
            if (!(statement is ExpressionStatementSyntax command)
                || !(command.Expression is MethodCallExpressionSyntax method)
                || method.Identifier.ValueText != "SetPlacement"
                || !(method.Expression is FunctionCallExpressionSyntax get)
                || !IsPortAccess(get.Expression)
                || !(LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(get.Expression)) is IdentifierNameSyntax style)
                || !_scope.Value.IsGlobalStaticMemberAt(style, "GetPort")
                || !(method.Argument is ExpressionListFunctionArgumentSyntax args)
                || args.Expressions.Count != 1
                || !TryReadCall(args.Expressions[0], "Placement3D", out var placement)
                || !TryReadTriple(placement.Expressions[0], "Point3D", out var origin)
                || !TryReadTriple(placement.Expressions[1], "Vector3D", out var z)
                || !TryReadTriple(placement.Expressions[2], "Vector3D", out var x))
                return false;

            string name = PortName(get);
            if (string.IsNullOrEmpty(name))
                return false;
            var nameSpan = LuaLexicalScope.WithoutParentheses(((ExpressionListFunctionArgumentSyntax)get.Argument).Expressions[0]).Span;
            var numbers = origin.Concat(z).Concat(x).ToArray();
            _portPlacements.Add(new LuaConstruction(name, "port", ConstructionOutput.Auxiliary, statement.Span.Start,
                statement.Span.Length, Dependencies(numbers), numbers, comments: GetInternalComments(statement),
                portNameOffset: nameSpan.Start, portNameLength: nameSpan.Length));
            _placementAccesses.Add(get.Expression.Span.Start);
            return true;
        }

        private string[] ReadOtherPortReferences(CompilationUnitSyntax root)
        {
            // Alias, nested calls and dynamic names are not safe to replace from a card.
            return root.DescendantNodes().OfType<ExpressionSyntax>()
                .Where(access => IsPortAccess(access) && !_placementAccesses.Contains(access.Span.Start))
                .Select(access => access.Parent is FunctionCallExpressionSyntax call && call.Expression == access
                    ? PortName(call) : null).Distinct(StringComparer.Ordinal).ToArray();
        }

        private static bool IsPortAccess(ExpressionSyntax access) =>
            LuaLexicalScope.StaticMemberName(access) == "GetPort"
            && LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(access)) is IdentifierNameSyntax owner
            && owner.Identifier.ValueText == "Style";

        private static string PortName(FunctionCallExpressionSyntax call) =>
            call.Argument is ExpressionListFunctionArgumentSyntax args && args.Expressions.Count == 1
            && LuaLexicalScope.WithoutParentheses(args.Expressions[0]) is LiteralExpressionSyntax text
            && text.Kind() == SyntaxKind.StringLiteralExpression ? text.Token.ValueText : null;
    }
}
