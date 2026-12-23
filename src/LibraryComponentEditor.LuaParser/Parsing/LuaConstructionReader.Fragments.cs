using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        // Inspect only executable fragments the static reader did not represent.
        // Function definitions are not executions of their bodies. Reuse the
        // same traversal/name resolution for Boolean and publication diagnostics,
        // before forgetting bindings in the opaque statement.
        private void InspectUnsupportedFragment(StatementSyntax statement)
        {
            if (statement is LocalFunctionDeclarationStatementSyntax || statement is FunctionDeclarationStatementSyntax)
                return;
            foreach (var node in statement.DescendantNodes(node => !(node is AnonymousFunctionExpressionSyntax) &&
                !(node is LocalFunctionDeclarationStatementSyntax) && !(node is FunctionDeclarationStatementSyntax)))
            {
                ExpressionSyntax receiver;
                string member;
                if (node is MethodCallExpressionSyntax method)
                {
                    receiver = method.Expression;
                    member = method.Identifier.ValueText;
                }
                else if (node is FunctionCallExpressionSyntax call)
                {
                    var callee = LuaLexicalScope.WithoutParentheses(call.Expression);
                    receiver = LuaLexicalScope.ReceiverOf(callee);
                    member = callee is IdentifierNameSyntax name ? name.Identifier.ValueText : LuaLexicalScope.StaticMemberName(callee);
                }
                else
                    continue;

                WarnUnsupportedBooleanCall(receiver, member);
                NoteUnresolvedGeometryCall(receiver, member);
            }
        }
    }
}
