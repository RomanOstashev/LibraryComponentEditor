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

        internal IVariable FindVariable(IdentifierNameSyntax identifier) => _script.GetVariable(identifier);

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
