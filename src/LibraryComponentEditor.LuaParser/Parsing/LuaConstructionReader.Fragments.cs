using System;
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
                ApplyDeferredEffects();
        }

        private readonly Dictionary<string, List<LuaConstruction>> _basisDeclarations =
            new Dictionary<string, List<LuaConstruction>>(StringComparer.Ordinal);
        private bool _deferredBasisRead;

        private void RegisterBasisDeclaration(LuaConstruction node)
        {
            if (!_basisDeclarations.TryGetValue(node.SolidName, out var declarations))
            {
                declarations = new List<LuaConstruction>();
                _basisDeclarations.Add(node.SolidName, declarations);
            }
            declarations.Add(node);
        }

        // A function body is not executed when it is declared. Record the
        // possible effects now, while the captured lexical binding is still
        // known, and activate them when an opaque call can execute user code.
        private void RecordDeferredEffects(SyntaxNode function)
        {
            foreach (var node in function.DescendantNodes())
            {
                ObserveStdlWrite(node, _deferredStdlGlobals);
                if (node is IdentifierNameSyntax name && IsKnownBasisRead(name))
                    _deferredBasisRead = true;
            }
        }

        private void ApplyDeferredEffects()
        {
            _shadowedStdlGlobals.UnionWith(_deferredStdlGlobals);
            if (_deferredBasisRead)
                WarnUnsupportedSolid("Система координат используется в вызванном нераспознанном фрагменте Lua.");
        }

        private bool IsKnownBasisRead(IdentifierNameSyntax name)
        {
            // Retain accepted declaration identities even after an unknown
            // statement clears the current value bindings. The guide still
            // represents that accepted object and a closure can still use it.
            if (!_basisDeclarations.TryGetValue(name.Identifier.ValueText, out var declarations))
                return false;
            var variable = _scope.Value.FindVariable(name);
            if (variable == null || !variable.ReadLocations.Any(read => read.Span == name.Span))
                return false;
            // A same-named local in another lexical scope is not this frame.
            return variable.WriteLocations.Any(write => declarations.Any(entry =>
                write.Span.Start >= entry.DeclarationStart && write.Span.Start < entry.Start + entry.Length));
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
                (LuaPrimitiveSignatures.IsTransform(member) || member == LuaPrimitiveSignatures.CloneOperation))
                WarnUnsupportedSolid("Преобразование системы координат вне объявления. Используйте цепочку методов в объявлении или Clone.");
            if (member == LuaPrimitiveSignatures.TransformOperation && receiver is IdentifierNameSyntax solid &&
                _bindings.TryGetValue(solid.Identifier.ValueText, out int index) && IsCurrentPhysicalBody(index))
            {
                var variable = _scope.Value.FindVariable(solid);
                var declaration = _nodes[index];
                if (variable != null && variable.WriteLocations.Any(write => write.Span.Start >= declaration.DeclarationStart &&
                    write.Span.Start < declaration.Start + declaration.Length))
                    WarnUnsupportedSolid("Преобразование тела требует поддерживаемого объявления Transform(placement:GetMatrix()).");
            }
            WarnUnsupportedBooleanCall(receiver, directCallee, member);
            NoteUnresolvedGeometryCall(receiver, member);
        }
    }
}
