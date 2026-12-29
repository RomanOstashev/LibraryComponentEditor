using System;
using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;
using Loretta.CodeAnalysis.Text;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed class LuaStyleReferences
    {
        private readonly LuaLexicalScope _scope;
        private readonly List<LuaParameterReference> _references = new List<LuaParameterReference>();
        private readonly Dictionary<TextSpan, (int Reference, string Method)> _valueAccesses = new Dictionary<TextSpan, (int, string)>();
        private readonly Dictionary<IVariable, bool> _tables = new Dictionary<IVariable, bool>();
        private readonly HashSet<string> _unresolvedGroups = new HashSet<string>(StringComparer.Ordinal);

        internal LuaStyleReferences(CompilationUnitSyntax root, string text, Lazy<LuaLexicalScope> scope)
        {
            bool hasParameters = text.IndexOf("GetParameter", System.StringComparison.Ordinal) >= 0;
            bool hasStyle = text.IndexOf("Style", StringComparison.Ordinal) >= 0;
            if (!hasParameters && !hasStyle && text.IndexOf("math", StringComparison.Ordinal) < 0)
                return;

            _scope = scope.Value;
            if (hasParameters)
            foreach (var expression in root.DescendantNodes().OfType<ExpressionSyntax>())
            {
                if (TryGlobalCall(expression, "Style", "GetParameter", 2, out var arguments)
                    && TryString(arguments.Expressions[0], out var group)
                    && TryString(arguments.Expressions[1], out var parameter))
                {
                    int index = Add(group, parameter);
                    if (expression.Parent is MethodCallExpressionSyntax call && call.Expression == expression
                        && call.Identifier.ValueText == "GetValue"
                        && call.Argument is ExpressionListFunctionArgumentSyntax args && args.Expressions.Count == 0)
                        _valueAccesses.Add(call.Span, (index, "GetParameter"));
                }
                else if (TryGlobalCall(expression, "Style", "GetParameterGroup", 1, out arguments)
                    && TryString(arguments.Expressions[0], out group))
                {
                    Add(group);
                }
                else if (TryKey(expression, out var table, out var key))
                {
                    if (IsParameterTable(table))
                        Add(key);
                    else if (TryGroup(table, out group))
                        _valueAccesses.Add(expression.Span, (Add(group, key), "GetParameterValues"));
                }
            }
            if (hasStyle)
                InspectUnresolvedReferences(root);
        }

        internal string[] UnresolvedGroups => _unresolvedGroups.ToArray();
        internal LuaParameterReference[] References => _references.ToArray();

        private void InspectUnresolvedReferences(CompilationUnitSyntax root)
        {
            foreach (var expression in root.DescendantNodes().OfType<ExpressionSyntax>())
            {
                if (_scope.IsGlobalTableObject(expression, "Style"))
                {
                    var receiver = LuaLexicalScope.OutermostParentheses(expression);
                    if (!(receiver.Parent is ExpressionSyntax access) || LuaLexicalScope.ReceiverOf(access) != receiver
                        || LuaLexicalScope.StaticMemberName(access) == null)
                        _unresolvedGroups.Add(null); // The Style object or a dynamic member escaped.
                }

                if (_scope.IsGlobalEnvironmentObject(expression) && !(expression is ParenthesizedExpressionSyntax))
                {
                    var receiver = LuaLexicalScope.OutermostParentheses(expression);
                    if (!(receiver.Parent is ExpressionSyntax access) || LuaLexicalScope.ReceiverOf(access) != receiver
                        || LuaLexicalScope.StaticMemberName(access) == null)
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

        internal bool TryRead(ExpressionSyntax expression, out int reference, out string method)
        {
            bool found = _valueAccesses.TryGetValue(expression.Span, out var value);
            reference = value.Reference;
            method = value.Method;
            return found;
        }

        internal bool IsTableDeclaration(ExpressionSyntax expression) =>
            TryGlobalCall(expression, "Style", "GetParameterValues", 0, out _);

        internal bool IsGroupDeclaration(ExpressionSyntax expression) => TryReadGroup(expression, out _);

        private bool TryGroup(ExpressionSyntax expression, out LuaParameterKey key)
        {
            if (TryReadGroup(expression, out key))
                return true;
            return expression is IdentifierNameSyntax identifier
                && TryReadOnlyLocal(FindVariable(identifier), out var initial)
                && TryReadGroup(initial, out key);
        }

        private bool TryReadGroup(ExpressionSyntax expression, out LuaParameterKey key) =>
            TryKey(expression, out var source, out key) && IsParameterTable(source);

        internal bool TryRadians(ExpressionSyntax expression, out ExpressionSyntax operand)
        {
            operand = null;
            if (!TryGlobalCall(expression, "math", "rad", 1, out var args))
                return false;
            operand = args.Expressions[0];
            return true;
        }

        internal bool IsPi(ExpressionSyntax expression) =>
            expression is MemberAccessExpressionSyntax member && _scope?.IsGlobalMember(member, "math", "pi") == true;

        internal bool TryMinMax(ExpressionSyntax expression, out string operation, out ExpressionSyntax[] operands)
        {
            operation = null;
            operands = null;
            foreach (string method in new[] { "min", "max" })
                if (TryGlobalCall(expression, "math", method, -1, out var args) && args.Expressions.Count > 0)
                {
                    operation = method;
                    operands = args.Expressions.ToArray();
                    return true;
                }
            return false;
        }

        private int Add(LuaParameterKey group, LuaParameterKey parameter = null)
        {
            int index = _references.Count;
            _references.Add(new LuaParameterReference(group, parameter));
            return index;
        }

        private bool IsParameterTable(ExpressionSyntax expression)
        {
            if (IsTableDeclaration(expression))
                return true;
            if (!(expression is IdentifierNameSyntax identifier))
                return false;
            var variable = FindVariable(identifier);
            if (variable == null)
                return false;
            if (!_tables.TryGetValue(variable, out bool isTable))
            {
                isTable = TryReadOnlyLocal(variable, out var value) && IsTableDeclaration(value)
                    && variable.ReadLocations.All(GroupReadIsSafe);
                _tables.Add(variable, isTable);
            }
            return isTable;
        }

        private static bool TryReadOnlyLocal(IVariable variable, out ExpressionSyntax value)
        {
            value = null;
            if (!(variable?.Declaration is LocalVariableDeclarationStatementSyntax local)
                || local.Names.Count != 1 || local.EqualsValues?.Values.Count != 1
                || local.Names[0].Attribute?.Identifier.ValueText == "close"
                || variable.WriteLocations.Count() != 1 || !variable.ReadLocations.All(IsKeyRead))
                return false;
            value = local.EqualsValues.Values[0];
            return true;
        }

        private static bool IsKeyRead(SyntaxNode read) =>
            read.Parent is ExpressionSyntax access && LuaLexicalScope.ReceiverOf(access) == read && !LuaLexicalScope.IsAssignmentTarget(access);

        private bool GroupReadIsSafe(SyntaxNode tableUse)
        {
            // A group may be indexed directly or captured by a local used only for further reads.
            var group = tableUse.Parent;
            if (IsKeyRead(group))
                return true;
            if (!(group.Parent?.Parent is LocalVariableDeclarationStatementSyntax alias) || alias.Names.Count != 1)
                return false;
            return TryReadOnlyLocal(FindVariable(alias.Names[0].IdentifierName), out var initial)
                && initial == group;
        }

        internal IVariable FindVariable(IdentifierNameSyntax identifier) => _scope?.FindVariable(identifier);

        private bool TryGlobalCall(ExpressionSyntax expression, string owner, string method, int count,
            out ExpressionListFunctionArgumentSyntax args)
        {
            args = null;
            return _scope != null && _scope.TryGlobalCall(expression, owner, method, count, out args);
        }

        private static bool TryKey(ExpressionSyntax expression, out ExpressionSyntax receiver, out LuaParameterKey key)
        {
            if (expression is MemberAccessExpressionSyntax member)
            {
                var token = member.MemberName;
                receiver = member.Expression;
                key = new LuaParameterKey(token.ValueText, token.Span.Start, token.Span.Length, member.DotSeparator.Span.Start);
                return true;
            }
            if (expression is ElementAccessExpressionSyntax element && TryString(element.KeyExpression, out key))
            {
                receiver = element.Expression;
                return true;
            }

            receiver = null;
            key = null;
            return false;
        }

        private static bool TryString(ExpressionSyntax expression, out LuaParameterKey key)
        {
            key = null;
            if (!(expression is LiteralExpressionSyntax literal) || literal.Kind() != SyntaxKind.StringLiteralExpression)
                return false;
            key = new LuaParameterKey(literal.Token.ValueText, literal.Span.Start, literal.Span.Length);
            return true;
        }
    }
}
