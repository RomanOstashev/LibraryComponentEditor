using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis.Text;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private readonly List<LuaConstruction> _portPlacements = new List<LuaConstruction>();
        private readonly HashSet<int> _knownPortAccesses = new HashSet<int>();

        private bool TryReadPortPlacement(StatementSyntax statement)
        {
            if (!TryReadPortCall(statement, "SetPlacement", 1, out var port)
                || !TryReadCall(port.Arguments.Expressions[0], "Placement3D", out var placement)
                || !TryReadTriple(placement.Expressions[0], "Point3D", out var origin)
                || !TryReadTriple(placement.Expressions[1], "Vector3D", out var z)
                || !TryReadTriple(placement.Expressions[2], "Vector3D", out var x))
                return false;

            var numbers = origin.Concat(z).Concat(x).ToArray();
            _portPlacements.Add(new LuaConstruction(port.Name, "port", ConstructionOutput.Auxiliary, statement.Span.Start,
                statement.Span.Length, Dependencies(numbers), numbers, comments: GetInternalComments(statement),
                portNameOffset: port.NameSpan.Start, portNameLength: port.NameSpan.Length));
            _knownPortAccesses.Add(port.AccessOffset);
            return true;
        }

        private bool TryReadPortCall(StatementSyntax statement, string method, int argumentCount,
            out (string Name, TextSpan NameSpan, int AccessOffset, ExpressionListFunctionArgumentSyntax Arguments) port)
        {
            port = default;
            if (!(statement is ExpressionStatementSyntax command)
                || !(command.Expression is MethodCallExpressionSyntax call)
                || call.Identifier.ValueText != method
                || !(call.Expression is FunctionCallExpressionSyntax get)
                || !IsPortAccess(get.Expression)
                || !(LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(get.Expression)) is IdentifierNameSyntax style)
                || !_scope.Value.IsGlobalStaticMemberAt(style, "GetPort")
                || !(call.Argument is ExpressionListFunctionArgumentSyntax args)
                || args.Expressions.Count != argumentCount)
                return false;

            string name = PortName(get);
            if (string.IsNullOrEmpty(name))
                return false;
            var span = LuaLexicalScope.WithoutParentheses(((ExpressionListFunctionArgumentSyntax)get.Argument).Expressions[0]).Span;
            port = (name, span, get.Expression.Span.Start, args);
            return true;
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
