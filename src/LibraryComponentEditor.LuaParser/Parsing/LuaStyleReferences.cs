using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;
using Loretta.CodeAnalysis.Text;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed class LuaStyleReferences
    {
        private readonly Script _script;
        private readonly List<LuaParameterReference> _references = new List<LuaParameterReference>();
        private readonly Dictionary<TextSpan, int> _valueAccesses = new Dictionary<TextSpan, int>();
        private readonly Dictionary<IVariable, bool> _tables = new Dictionary<IVariable, bool>();

        internal LuaStyleReferences(CompilationUnitSyntax root, string text)
        {
            bool hasParameters = text.IndexOf("GetParameter", System.StringComparison.Ordinal) >= 0;
            if (!hasParameters && text.IndexOf("math", System.StringComparison.Ordinal) < 0)
                return;

            _script = new Script(ImmutableArray.Create(root.SyntaxTree));
            if (!hasParameters)
                return;
            foreach (var expression in root.DescendantNodes().OfType<ExpressionSyntax>())
            {
                if (TryCall(expression, "Style", "GetParameter", 2, out var arguments)
                    && TryString(arguments.Expressions[0], out var group)
                    && TryString(arguments.Expressions[1], out var parameter))
                {
                    int index = Add(group, parameter);
                    if (expression.Parent is MethodCallExpressionSyntax call && call.Expression == expression
                        && call.Identifier.ValueText == "GetValue"
                        && call.Argument is ExpressionListFunctionArgumentSyntax args && args.Expressions.Count == 0)
                        _valueAccesses.Add(call.Span, index);
                }
                else if (TryCall(expression, "Style", "GetParameterGroup", 1, out arguments)
                    && TryString(arguments.Expressions[0], out group))
                {
                    Add(group);
                }
                else if (TryKey(expression, out var table, out var key))
                {
                    if (IsParameterTable(table))
                        Add(key);
                    else if (TryGroup(table, out group))
                        _valueAccesses.Add(expression.Span, Add(group, key));
                }
            }
        }

        internal LuaParameterReference[] References => _references.ToArray();

        internal bool TryRead(ExpressionSyntax expression, out int reference) =>
            _valueAccesses.TryGetValue(expression.Span, out reference);

        internal bool IsTableDeclaration(ExpressionSyntax expression) =>
            TryCall(expression, "Style", "GetParameterValues", 0, out _);

        internal bool IsGroupDeclaration(ExpressionSyntax expression) => TryReadGroup(expression, out _);

        private bool TryGroup(ExpressionSyntax expression, out LuaParameterKey key)
        {
            if (TryReadGroup(expression, out key))
                return true;
            return expression is IdentifierNameSyntax identifier
                && TryReadOnlyLocal(_script?.GetVariable(identifier), out var initial)
                && TryReadGroup(initial, out key);
        }

        private bool TryReadGroup(ExpressionSyntax expression, out LuaParameterKey key) =>
            TryKey(expression, out var source, out key) && IsParameterTable(source);

        internal bool TryRadians(ExpressionSyntax expression, out ExpressionSyntax operand)
        {
            operand = null;
            if (!TryCall(expression, "math", "rad", 1, out var args))
                return false;
            operand = args.Expressions[0];
            return true;
        }

        internal bool IsPi(ExpressionSyntax expression) =>
            expression is MemberAccessExpressionSyntax member && IsGlobalMember(member, "math", "pi");

        internal bool TryMinMax(ExpressionSyntax expression, out string operation, out ExpressionSyntax[] operands)
        {
            operation = null;
            operands = null;
            foreach (string method in new[] { "min", "max" })
                if (TryCall(expression, "math", method, -1, out var args) && args.Expressions.Count > 0)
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
            var variable = _script?.GetVariable(identifier);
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
            read.Parent is ExpressionSyntax access && ReceiverOf(access) == read && !IsAssignmentTarget(access);

        private bool GroupReadIsSafe(SyntaxNode tableUse)
        {
            // A group may be indexed directly or captured by a local used only for further reads.
            var group = tableUse.Parent;
            if (IsKeyRead(group))
                return true;
            if (!(group.Parent?.Parent is LocalVariableDeclarationStatementSyntax alias) || alias.Names.Count != 1)
                return false;
            return TryReadOnlyLocal(_script.GetVariable(alias.Names[0].IdentifierName), out var initial)
                && initial == group;
        }

        private static ExpressionSyntax ReceiverOf(ExpressionSyntax access) =>
            access is MemberAccessExpressionSyntax member ? member.Expression
            : (access as ElementAccessExpressionSyntax)?.Expression;

        private static bool IsAssignmentTarget(ExpressionSyntax access)
        {
            while (access.Parent is ExpressionSyntax parent && ReceiverOf(parent) == access)
                access = parent;
            return access.Parent is AssignmentStatementSyntax assignment && assignment.Variables.Contains(access);
        }

        private bool TryCall(ExpressionSyntax expression, string owner, string method, int count,
            out ExpressionListFunctionArgumentSyntax args)
        {
            args = null;
            if (!(expression is FunctionCallExpressionSyntax call)
                || !(call.Expression is MemberAccessExpressionSyntax member)
                || !IsGlobalMember(member, owner, method)
                || !(call.Argument is ExpressionListFunctionArgumentSyntax arguments) || (count >= 0 && arguments.Expressions.Count != count))
                return false;

            args = arguments;
            return true;
        }

        private bool IsGlobalMember(MemberAccessExpressionSyntax member, string owner, string method)
        {
            if (!(member.Expression is IdentifierNameSyntax name) || name.Identifier.ValueText != owner
                || member.MemberName.ValueText != method)
                return false;

            var variable = _script?.GetVariable(name);
            return variable?.Kind == VariableKind.Global && !variable.WriteLocations.Any()
                && !variable.ReadLocations.Any(read => read.Parent is ExpressionSyntax access && IsAssignmentTarget(access));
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
