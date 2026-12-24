using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        // Inspect only executable fragments the static reader did not represent.
        // Function headers are writes, but their bodies are deferred. Visit an
        // assignment's expressions before invalidating its destination binding.
        private void InspectUnsupportedFragment(StatementSyntax statement)
        {
            bool mayInvokeUserCode = false;
            var pending = new Stack<(SyntaxNode Node, bool AfterAssignment)>();
            pending.Push((statement, false));
            while (pending.Count != 0)
            {
                var item = pending.Pop();
                var node = item.Node;
                if (item.AfterAssignment && node is AssignmentStatementSyntax assigned)
                {
                    foreach (var target in assigned.Variables.OfType<IdentifierNameSyntax>())
                        ForgetGeometryBinding(target);
                    continue;
                }

                if (node is AnonymousFunctionExpressionSyntax || node is LocalFunctionDeclarationStatementSyntax)
                {
                    RecordDeferredStdlWrites(node);
                    continue;
                }
                if (node is FunctionDeclarationStatementSyntax declaration)
                {
                    RecordStdlFunctionDeclaration(declaration, _shadowedStdlGlobals);
                    RecordDeferredStdlWrites(declaration);
                    if (declaration.Name is SimpleFunctionNameSyntax name)
                        ForgetGeometryBinding(name);
                    continue;
                }
                if (node is AssignmentStatementSyntax assignment)
                {
                    RecordStdlAssignment(assignment, _shadowedStdlGlobals);
                    pending.Push((node, true));
                }

                if (node is FunctionCallExpressionSyntax functionCall)
                {
                    RecordRawSet(functionCall, _shadowedStdlGlobals);
                    mayInvokeUserCode |= !TryRawSetEnvironment(functionCall, out _);
                }
                else if (node is MethodCallExpressionSyntax)
                    mayInvokeUserCode = true;
                else if (node is IdentifierNameSyntax environment)
                    RecordEnvironmentEscape(environment, _shadowedStdlGlobals);
                InspectUnsupportedCall(node);
                foreach (var child in node.ChildNodes().Reverse())
                    pending.Push((child, false));
            }
            if (mayInvokeUserCode)
                ApplyDeferredStdlWrites();
        }

        private void InspectUnsupportedCall(SyntaxNode node)
        {
            ExpressionSyntax receiver;
            IdentifierNameSyntax directCallee = null;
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
                directCallee = callee as IdentifierNameSyntax;
                member = directCallee?.Identifier.ValueText ?? LuaLexicalScope.StaticMemberName(callee);
            }
            else
                return;

            WarnUnsupportedBooleanCall(receiver, directCallee, member);
            NoteUnresolvedGeometryCall(receiver, member);
        }
    }
}
