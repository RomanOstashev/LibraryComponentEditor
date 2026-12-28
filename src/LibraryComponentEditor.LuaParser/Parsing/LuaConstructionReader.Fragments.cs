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
                    RecordDeferredEffects(node);
                    continue;
                }
                if (node is FunctionDeclarationStatementSyntax declaration)
                {
                    RecordStdlFunctionDeclaration(declaration, _shadowedStdlGlobals);
                    RecordDeferredEffects(declaration);
                    if (declaration.Name is SimpleFunctionNameSyntax name)
                        ForgetGeometryBinding(name);
                    continue;
                }
                if (node is AssignmentStatementSyntax)
                    pending.Push((node, true));

                // An opaque read can retain a mutable object, even if its
                // eventual mutation is through a different alias or closure.
                if (node is IdentifierNameSyntax mutableName && PotentialMutableRead(mutableName) is ConstructionOutput output)
                    WarnUnsupportedMutableRead(output, deferred: false);
                mayInvokeUserCode |= ObserveStdlWrite(node, _shadowedStdlGlobals);
                InspectUnsupportedCall(node);
                foreach (var child in node.ChildNodes().Reverse())
                    pending.Push((child, false));
            }
            if (mayInvokeUserCode)
                ApplyDeferredEffects();
        }

        // A function body is not executed when it is declared. Record the
        // possible effects now, while the captured lexical binding is still
        // known, and activate them when an opaque call can execute user code.
        private void RecordDeferredEffects(SyntaxNode function)
        {
            foreach (var node in function.DescendantNodes())
            {
                ObserveStdlWrite(node, _deferredStdlGlobals);
                if (node is IdentifierNameSyntax mutableName && PotentialMutableRead(mutableName) is ConstructionOutput output)
                    _deferredMutableReads.Add(output);
            }
        }

        private void ApplyDeferredEffects()
        {
            _shadowedStdlGlobals.UnionWith(_deferredStdlGlobals);
            foreach (var output in _deferredMutableReads)
                WarnUnsupportedMutableRead(output, deferred: true);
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

            if (LuaLexicalScope.WithoutParentheses(receiver) is IdentifierNameSyntax target &&
                (LuaPrimitiveSignatures.IsTransform(member) || member == LuaPrimitiveSignatures.CloneOperation))
            {
                var known = KnownMutableRead(target);
                if (known == ConstructionOutput.Auxiliary)
                    WarnUnsupportedSolid("Преобразование системы координат вне объявления. Используйте цепочку методов в объявлении или Clone.");
                else if (known == ConstructionOutput.Solid && LuaPrimitiveSignatures.IsTransform(member))
                    WarnUnsupportedSolid($"Преобразование тела {member} вне поддерживаемого объявления. Используйте цепочку методов до AddSolid.");
            }
            WarnUnsupportedBooleanCall(receiver, directCallee, member);
            NoteUnresolvedGeometryCall(receiver, member);
        }
    }
}
