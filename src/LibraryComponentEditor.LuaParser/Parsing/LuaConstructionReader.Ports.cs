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
                .Where(access => !_placementAccesses.Contains(access.Span.Start) && IsPossiblePortAccess(access))
                .Select(access =>
                {
                    ExpressionSyntax target = access;
                    while (target.Parent is ParenthesizedExpressionSyntax parentheses)
                        target = parentheses;
                    return target.Parent is FunctionCallExpressionSyntax call && call.Expression == target
                        ? PortName(call) : null;
                }).Distinct(StringComparer.Ordinal).ToArray();
        }

        private bool IsPossiblePortAccess(ExpressionSyntax access)
        {
            bool dynamicMember = access is ElementAccessExpressionSyntax index
                && !(LuaLexicalScope.WithoutParentheses(index.KeyExpression) is LiteralExpressionSyntax);
            return (dynamicMember || LuaLexicalScope.StaticMemberName(access) == "GetPort")
                && IsPossibleStyleReceiver(LuaLexicalScope.ReceiverOf(access));
        }

        private bool IsPossibleStyleReceiver(ExpressionSyntax receiver)
        {
            var visited = new HashSet<IVariable>();
            while (LuaLexicalScope.WithoutParentheses(receiver) is IdentifierNameSyntax name)
            {
                if (name.Identifier.ValueText == "Style")
                    return true;

                var variable = _scope.Value.FindVariable(name);
                if (variable == null || !visited.Add(variable)
                    || !(variable.Declaration is LocalVariableDeclarationStatementSyntax local)
                    || local.Names.Count != 1 || local.EqualsValues?.Values.Count != 1)
                    return false;
                receiver = local.EqualsValues.Values[0];
            }
            return false;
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
