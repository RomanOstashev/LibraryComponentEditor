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
            int connectorReference = PipeParameter(args.Expressions[0]);
            if (string.IsNullOrEmpty(name) || connector == null && connectorReference < 0)
                return false;

            LuaNumber[] numbers = System.Array.Empty<LuaNumber>();
            string thread = null;
            int threadReference = -1;
            var diameter = args.Expressions[1];
            if (connectorReference >= 0)
            {
                if (!(LuaLexicalScope.WithoutParentheses(diameter) is BinaryExpressionSyntax otherwise)
                    || otherwise.OperatorToken.Text != "or"
                    || !(LuaLexicalScope.WithoutParentheses(otherwise.Left) is BinaryExpressionSyntax threaded)
                    || threaded.OperatorToken.Text != "and"
                    || !(LuaLexicalScope.WithoutParentheses(threaded.Left) is BinaryExpressionSyntax condition)
                    || condition.OperatorToken.Text != "=="
                    || !SamePipeParameter(connectorReference, PipeParameter(condition.Left))
                    || PipeEnumMember(condition.Right, "PipeConnectorType") != "Thread"
                    || !ReadPipeThread(threaded.Right, out thread, out threadReference))
                    return false;
                diameter = otherwise.Right;
            }
            if (connector == "Thread")
            {
                if (!ReadPipeThread(diameter, out thread, out threadReference))
                    return false;
            }
            else
            {
                if (!TryReadNumber(diameter, out var dn))
                    return false;
                numbers = new[] { dn };
            }

            var span = LuaLexicalScope.WithoutParentheses(((ExpressionListFunctionArgumentSyntax)get.Argument).Expressions[0]).Span;
            _pipeConnections.Add(new LuaConstruction(name, connector ?? "PipeConnectorParameter", ConstructionOutput.Auxiliary, statement.Span.Start,
                statement.Span.Length, Dependencies(numbers), numbers, comments: GetInternalComments(statement),
                portNameOffset: span.Start, portNameLength: span.Length, pipeThreadSize: thread,
                pipeConnectorReference: connectorReference, pipeThreadReference: threadReference));
            _placementAccesses.Add(get.Expression.Span.Start);
            return true;
        }

        private int PipeParameter(ExpressionSyntax expression) =>
            _style.TryRead(LuaLexicalScope.WithoutParentheses(expression), out int reference) ? reference : -1;

        private bool SamePipeParameter(int first, int second)
        {
            if (second < 0)
                return false;
            var a = _style.References[first];
            var b = _style.References[second];
            return a.Parameter != null && b.Parameter != null &&
                a.Group.Name == b.Group.Name && a.Parameter.Name == b.Parameter.Name;
        }

        private bool ReadPipeThread(ExpressionSyntax expression, out string literal, out int reference)
        {
            literal = PipeEnumMember(expression, "PipeThreadSize");
            reference = PipeParameter(expression);
            return literal != null || reference >= 0;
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
