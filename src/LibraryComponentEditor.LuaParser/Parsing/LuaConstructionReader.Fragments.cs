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
                if (node is AssignmentStatementSyntax)
                    pending.Push((node, true));

                // An opaque use can retain an alias to this mutable frame.
                // Do not continue drawing a stale basis after that alias mutates it.
                if (node is IdentifierNameSyntax basisName && IsKnownBasisRead(basisName))
                    WarnUnsupportedSolid("Система координат используется в нераспознанном фрагменте Lua.");
                mayInvokeUserCode |= ObserveStdlWrite(node, _shadowedStdlGlobals);
                InspectUnsupportedCall(node);
                foreach (var child in node.ChildNodes().Reverse())
                    pending.Push((child, false));
            }
            if (mayInvokeUserCode)
                ApplyDeferredStdlWrites();
        }

        private bool IsKnownBasisRead(IdentifierNameSyntax name)
        {
            if (!_bindings.TryGetValue(name.Identifier.ValueText, out int index) || !IsPlacement(index))
                return false;
            var variable = _scope.Value.FindVariable(name);
            if (variable == null || !variable.ReadLocations.Any(read => read.Span == name.Span))
                return false;
            var entry = _nodes[index];
            // A same-named local in another lexical scope is not this frame.
            return variable.WriteLocations.Any(write => write.Span.Start >= entry.DeclarationStart &&
                write.Span.Start < entry.Start + entry.Length);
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

            if (receiver is IdentifierNameSyntax basis && IsKnownBasisRead(basis) &&
                (LuaPrimitiveSignatures.IsTransform(member) || member == "Scale" || member == LuaPrimitiveSignatures.CloneOperation))
                WarnUnsupportedSolid("Преобразование системы координат вне объявления. Используйте цепочку методов в объявлении или Clone.");
            WarnUnsupportedBooleanCall(receiver, directCallee, member);
            NoteUnresolvedGeometryCall(receiver, member);
        }
    }
}
