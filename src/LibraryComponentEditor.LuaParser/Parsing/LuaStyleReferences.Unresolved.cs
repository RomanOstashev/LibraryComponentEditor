using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaStyleReferences
    {
        private void InspectUnresolvedReferences(CompilationUnitSyntax root)
        {
            foreach (var expression in root.DescendantNodes().OfType<ExpressionSyntax>())
            {
                if (_scope.IsGlobalTableObject(expression, "Style"))
                {
                    var receiver = LuaLexicalScope.OutermostParentheses(expression);
                    if (!LuaLexicalScope.IsReceiverOfStaticMember(receiver))
                        _unresolvedGroups.Add(null); // The Style object or a dynamic member escaped.
                }

                if (_scope.IsGlobalEnvironmentObject(expression) && !(expression is ParenthesizedExpressionSyntax))
                {
                    var receiver = LuaLexicalScope.OutermostParentheses(expression);
                    if (!LuaLexicalScope.IsReceiverOfStaticMember(receiver))
                    {
                        bool directOtherWrite = receiver.Parent is ExpressionListFunctionArgumentSyntax arguments
                            && arguments.Expressions.Count == 3 && arguments.Expressions[0] == receiver
                            && arguments.Parent is FunctionCallExpressionSyntax write
                            && LuaLexicalScope.WithoutParentheses(write.Expression) is IdentifierNameSyntax rawset
                            && rawset.Identifier.ValueText == "rawset" && _scope.IsUnmodifiedGlobal(rawset)
                            && LuaLexicalScope.StaticStringValue(arguments.Expressions[1]) is string key
                            && key != "Style" && key != "_ENV";
                        if (!directOtherWrite)
                            _unresolvedGroups.Add(null);
                    }
                }
                var owner = LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(expression));
                if (!_scope.IsGlobalTableObject(owner, "Style"))
                    continue;
                bool directStyle = owner is IdentifierNameSyntax;
                string method = LuaLexicalScope.StaticMemberName(expression);
                if (method != "GetParameter" && method != "GetParameterGroup" && method != "GetParameterValues")
                    continue;
                if (LuaLexicalScope.IsAssignmentTarget(expression))
                    continue;

                var callee = LuaLexicalScope.OutermostParentheses(expression);
                if (!(callee.Parent is FunctionCallExpressionSyntax call) || call.Expression != callee
                    || !(call.Argument is ExpressionListFunctionArgumentSyntax args))
                {
                    _unresolvedGroups.Add(null); // Aliased API: arguments cannot be reliably associated.
                    continue;
                }

                if (method == "GetParameterValues")
                {
                    if (directStyle && IsTableDeclaration(call))
                        InspectTableUsage(call, null, table: true);
                    else
                        _unresolvedGroups.Add(null);
                    continue;
                }

                var group = args.Expressions.Count > 0 ? LuaLexicalScope.StaticStringValue(args.Expressions[0]) : null;
                if (method == "GetParameter" && directStyle && TryGlobalCall(call, "Style", method, 2, out _)
                    && group != null && TryString(args.Expressions[1], out _))
                    continue; // Existing literal reference is fully editable.
                if (method == "GetParameterGroup" && directStyle && TryGlobalCall(call, "Style", method, 1, out _)
                    && group != null && LuaLexicalScope.OutermostParentheses(call).Parent is ExpressionStatementSyntax)
                    continue; // Standalone literal group reference, already represented.
                _unresolvedGroups.Add(group);
            }
        }

        private void InspectTableUsage(ExpressionSyntax expression, string group, bool table)
        {
            var receiver = LuaLexicalScope.OutermostParentheses(expression);
            if (receiver.Parent is ExpressionSyntax access && LuaLexicalScope.ReceiverOf(access) == receiver
                && !LuaLexicalScope.IsAssignmentTarget(access))
            {
                if (!TryKey(access, out _, out var key))
                {
                    _unresolvedGroups.Add(group);
                    return;
                }
                if (table)
                    InspectTableUsage(access, key.Name, table: false);
                else if (!_valueAccesses.ContainsKey(access.Span))
                    _unresolvedGroups.Add(group);
                return;
            }

            // Follow only the same proven read-only local aliases used by
            // the literal reference reader; an opaque use might read any key.
            if (receiver.Parent?.Parent is LocalVariableDeclarationStatementSyntax local
                && local.Names.Count == 1 && TryReadOnlyLocal(FindVariable(local.Names[0].IdentifierName), out var initial)
                && initial.Span == receiver.Span)
            {
                foreach (var read in FindVariable(local.Names[0].IdentifierName).ReadLocations.OfType<ExpressionSyntax>())
                    InspectTableUsage(read, group, table);
                return;
            }
            if (!(receiver.Parent is ExpressionStatementSyntax))
                _unresolvedGroups.Add(group);
        }
    }
}
