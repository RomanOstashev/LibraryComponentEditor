using System.Collections.Generic;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private readonly List<LuaConstruction> _pipeConnections = new List<LuaConstruction>();

        private bool TryReadPipeConnection(StatementSyntax statement)
        {
            if (!(statement is ExpressionStatementSyntax command)
                || !(command.Expression is MethodCallExpressionSyntax call)
                || call.Identifier.ValueText != "SetPipeParameters"
                || !(call.Expression is FunctionCallExpressionSyntax get)
                || !IsPortAccess(get.Expression)
                || !(LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(get.Expression)) is IdentifierNameSyntax style)
                || !_scope.Value.IsGlobalStaticMemberAt(style, "GetPort")
                || !(call.Argument is ExpressionListFunctionArgumentSyntax args) || args.Expressions.Count != 2)
                return false;

            string name = PortName(get);
            string connector = PipeEnumMember(args.Expressions[0], "PipeConnectorType");
            if (string.IsNullOrEmpty(name) || connector == null)
                return false;

            LuaNumber[] numbers = System.Array.Empty<LuaNumber>();
            string thread = null;
            if (connector == "Thread")
            {
                thread = PipeEnumMember(args.Expressions[1], "PipeThreadSize");
                if (thread == null)
                    return false;
            }
            else
            {
                if (!TryReadNumber(args.Expressions[1], out var dn))
                    return false;
                numbers = new[] { dn };
            }

            var span = LuaLexicalScope.WithoutParentheses(((ExpressionListFunctionArgumentSyntax)get.Argument).Expressions[0]).Span;
            _pipeConnections.Add(new LuaConstruction(name, connector, ConstructionOutput.Auxiliary, statement.Span.Start,
                statement.Span.Length, Dependencies(numbers), numbers, comments: GetInternalComments(statement),
                portNameOffset: span.Start, portNameLength: span.Length, pipeThreadSize: thread));
            _placementAccesses.Add(get.Expression.Span.Start);
            return true;
        }

        private string PipeEnumMember(ExpressionSyntax expression, string owner)
        {
            expression = LuaLexicalScope.WithoutParentheses(expression);
            string member = LuaLexicalScope.StaticMemberName(expression);
            return member != null && LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(expression)) is IdentifierNameSyntax id
                && id.Identifier.ValueText == owner && _scope.Value.IsGlobalStaticMemberAt(id, member) ? member : null;
        }
    }
}
