using System.Collections.Immutable;
using System.Linq;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    // One lexical model for recognizing built-ins and tracking real local references.
    internal sealed class LuaLexicalScope
    {
        private readonly Script _script;

        internal LuaLexicalScope(CompilationUnitSyntax root) =>
            _script = new Script(ImmutableArray.Create(root.SyntaxTree));

        internal IVariable FindVariable(SyntaxNode identifier) => _script.GetVariable(identifier);

        internal bool IsGlobalBinding(SyntaxNode identifier) => FindVariable(identifier)?.Kind == VariableKind.Global;

        internal bool IsGlobalEnvironmentObject(ExpressionSyntax expression) =>
            WithoutParentheses(expression) is IdentifierNameSyntax name
            && (name.Identifier.ValueText == "_G" || name.Identifier.ValueText == "_ENV") && IsGlobalBinding(name);

        internal bool IsGlobalTableObject(ExpressionSyntax expression, string table)
        {
            expression = WithoutParentheses(expression);
            if (expression is IdentifierNameSyntax name)
                return name.Identifier.ValueText == table && IsGlobalBinding(name);
            return StaticMemberName(expression) == table && IsGlobalEnvironmentObject(ReceiverOf(expression));
        }

        internal static bool IsReceiverOfStaticMember(ExpressionSyntax receiver) =>
            receiver.Parent is ExpressionSyntax access && ReceiverOf(access) == receiver
            && StaticMemberName(access) != null;

        internal static ExpressionSyntax OutermostParentheses(ExpressionSyntax expression)
        {
            while (expression.Parent is ParenthesizedExpressionSyntax parentheses)
                expression = parentheses;
            return expression;
        }

        internal bool TryGlobalCall(ExpressionSyntax expression, string owner, string method, int count,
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

        internal bool IsGlobalMember(MemberAccessExpressionSyntax member, string owner, string method)
        {
            if (!(member.Expression is IdentifierNameSyntax name) || name.Identifier.ValueText != owner
                || member.MemberName.ValueText != method)
                return false;
            return IsUnmodifiedGlobal(name);
        }

        internal bool IsUnmodifiedGlobal(IdentifierNameSyntax name)
        {
            var variable = FindVariable(name);
            return variable?.Kind == VariableKind.Global && !variable.WriteLocations.Any()
                && !variable.ReadLocations.Any(read => read.Parent is ExpressionSyntax access && IsAssignmentTarget(access));
        }

        internal bool IsGlobalStaticMemberAt(IdentifierNameSyntax name, string method)
        {
            var variable = FindVariable(name);
            return variable?.Kind == VariableKind.Global
                && !variable.WriteLocations.Any(write => write.Span.Start < name.Span.Start)
                && !variable.ReadLocations.Any(read => read.Span.Start < name.Span.Start && OverwritesMember(read, method));
        }

        private static bool OverwritesMember(SyntaxNode name, string method)
        {
            // A qualified function declaration is also an assignment to the named member.
            // A longer path such as Style.Nested.Method does not write Style.Method.
            if (name is SimpleFunctionNameSyntax && name.Parent is FunctionNameSyntax member
                && member.Parent is FunctionDeclarationStatementSyntax)
                return member.Name.ValueText == method;

            var receiver = name;
            while (receiver.Parent is ParenthesizedExpressionSyntax parentheses)
                receiver = parentheses;
            if (!(receiver.Parent is ExpressionSyntax access) || ReceiverOf(access) != receiver
                || !(access.Parent is AssignmentStatementSyntax assignment) || !assignment.Variables.Contains(access))
                return false;

            // Only a known assignment to this same member suppresses the warning.
            return StaticMemberName(access) == method;
        }

        internal static string StaticMemberName(ExpressionSyntax access)
        {
            if (access is MemberAccessExpressionSyntax member)
                return member.MemberName.ValueText;
            return access is ElementAccessExpressionSyntax element ? StaticStringValue(element.KeyExpression) : null;
        }

        internal static string StaticStringValue(ExpressionSyntax expression) =>
            WithoutParentheses(expression) is LiteralExpressionSyntax key && key.Kind() == SyntaxKind.StringLiteralExpression
                ? key.Token.ValueText : null;

        internal static ExpressionSyntax ReceiverOf(ExpressionSyntax access) =>
            access is MemberAccessExpressionSyntax member ? member.Expression
            : (access as ElementAccessExpressionSyntax)?.Expression;

        internal static ExpressionSyntax WithoutParentheses(ExpressionSyntax expression)
        {
            while (expression is ParenthesizedExpressionSyntax parentheses)
                expression = parentheses.Expression;
            return expression;
        }

        internal static bool IsAssignmentTarget(ExpressionSyntax access)
        {
            while (access.Parent is ExpressionSyntax parent
                && (ReceiverOf(parent) == access || parent is ParenthesizedExpressionSyntax))
                access = parent;
            return access.Parent is AssignmentStatementSyntax assignment && assignment.Variables.Contains(access);
        }
    }
}
