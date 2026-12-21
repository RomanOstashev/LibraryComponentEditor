using System;
using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private readonly List<LuaConstruction> _portPlacements = new List<LuaConstruction>();
        private readonly HashSet<int> _placementAccesses = new HashSet<int>();

        private bool TryReadPortPlacement(StatementSyntax statement)
        {
            if (!(statement is ExpressionStatementSyntax command)
                || !(command.Expression is MethodCallExpressionSyntax method)
                || method.Identifier.ValueText != "SetPlacement"
                || !(method.Expression is FunctionCallExpressionSyntax get)
                || !IsPortAccess(get.Expression)
                || !(LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(get.Expression)) is IdentifierNameSyntax style)
                || !_scope.Value.IsGlobalStaticMemberAt(style, "GetPort")
                || !(method.Argument is ExpressionListFunctionArgumentSyntax args)
                || args.Expressions.Count != 1
                || !TryReadCall(args.Expressions[0], "Placement3D", out var placement)
                || !TryReadTriple(placement.Expressions[0], "Point3D", out var origin)
                || !TryReadTriple(placement.Expressions[1], "Vector3D", out var z)
                || !TryReadTriple(placement.Expressions[2], "Vector3D", out var x))
                return false;

            string name = PortName(get);
            if (string.IsNullOrEmpty(name))
                return false;
            var nameSpan = LuaLexicalScope.WithoutParentheses(((ExpressionListFunctionArgumentSyntax)get.Argument).Expressions[0]).Span;
            var numbers = origin.Concat(z).Concat(x).ToArray();
            _portPlacements.Add(new LuaConstruction(name, "port", ConstructionOutput.Auxiliary, statement.Span.Start,
                statement.Span.Length, Dependencies(numbers), numbers, comments: GetInternalComments(statement),
                portNameOffset: nameSpan.Start, portNameLength: nameSpan.Length));
            _placementAccesses.Add(get.Expression.Span.Start);
            return true;
        }

        private string[] ReadOtherPortReferences(CompilationUnitSyntax root)
        {
            // Alias, nested calls and dynamic names are not safe to replace from a card.
            var nodes = root.DescendantNodes().ToArray();
            var aliases = new HashSet<IVariable>();
            var forwards = new Dictionary<IVariable, List<IVariable>>();
            var trackedValues = new HashSet<int>();
            var pending = new Queue<IVariable>();
            foreach (var node in nodes)
            {
                if (node is LocalVariableDeclarationStatementSyntax local && local.EqualsValues != null)
                {
                    for (int i = 0; i < Math.Min(local.Names.Count, local.EqualsValues.Values.Count); i++)
                        Link(local.Names[i].IdentifierName, local.EqualsValues.Values[i]);
                }
                else if (node is AssignmentStatementSyntax assignment)
                {
                    for (int i = 0; i < Math.Min(assignment.Variables.Count, assignment.EqualsValues.Values.Count); i++)
                        Link(assignment.Variables[i] as IdentifierNameSyntax, assignment.EqualsValues.Values[i]);
                }
            }
            while (pending.Count != 0)
                if (forwards.TryGetValue(pending.Dequeue(), out var targets))
                    foreach (var target in targets)
                        MarkAlias(target);

            var references = new List<string>();
            foreach (var access in nodes.OfType<ExpressionSyntax>())
            {
                if (IsStyleTable(LuaLexicalScope.ReceiverOf(access)) && !_placementAccesses.Contains(access.Span.Start))
                {
                    if (IsDynamicMember(access) || LuaLexicalScope.StaticMemberName(access) == "GetPort")
                    {
                        var target = Outermost(access);
                        references.Add(target.Parent is FunctionCallExpressionSyntax call && call.Expression == target
                            ? PortName(call) : null);
                    }
                }
                bool environment = IsEnvironmentName(access);
                if ((environment || IsStyleTable(access)) && (environment || !trackedValues.Contains(access.Span.Start))
                    && !(access is ParenthesizedExpressionSyntax))
                {
                    var value = Outermost(access);
                    if ((!(value.Parent is ExpressionSyntax parent) || LuaLexicalScope.ReceiverOf(parent) != value)
                        && !LuaLexicalScope.IsAssignmentTarget(value)
                        && (!(access is IdentifierNameSyntax name)
                            || _scope.Value.FindVariable(name)?.ReadLocations.Any(read => read.Span == name.Span) == true))
                        references.Add(null); // The Style table or environment escapes into opaque code.
                }
            }
            return references.Distinct(StringComparer.Ordinal).ToArray();

            bool IsStyleTable(ExpressionSyntax expression)
            {
                expression = LuaLexicalScope.WithoutParentheses(expression);
                if (IsEnvironmentStyle(expression))
                    return true;
                if (!(expression is IdentifierNameSyntax name)
                    || name.Identifier.ValueText != "Style" && aliases.Count == 0)
                    return false;
                var variable = _scope.Value.FindVariable(name);
                return variable != null && (name.Identifier.ValueText == "Style" && variable.Kind == VariableKind.Global
                    || aliases.Contains(variable));
            }

            void Link(IdentifierNameSyntax target, ExpressionSyntax value)
            {
                if (target == null)
                    return;
                var to = _scope.Value.FindVariable(target);
                if (to == null)
                    return;
                value = LuaLexicalScope.WithoutParentheses(value);
                if (IsEnvironmentStyle(value))
                {
                    if (to.Kind != VariableKind.Global)
                        trackedValues.Add(value.Span.Start);
                    MarkAlias(to);
                    return;
                }
                if (!(value is IdentifierNameSyntax source))
                    return;
                var from = _scope.Value.FindVariable(source);
                if (from == null)
                    return;
                // A global assignment can also be reached through _ENV or _G.
                if (to.Kind != VariableKind.Global)
                    trackedValues.Add(source.Span.Start);
                if (source.Identifier.ValueText == "Style" && from.Kind == VariableKind.Global)
                    MarkAlias(to);
                if (!forwards.TryGetValue(from, out var targets))
                    forwards.Add(from, targets = new List<IVariable>());
                targets.Add(to);
            }

            void MarkAlias(IVariable variable)
            {
                if (aliases.Add(variable))
                    pending.Enqueue(variable);
            }
        }

        private static bool IsEnvironmentName(ExpressionSyntax expression) =>
            LuaLexicalScope.WithoutParentheses(expression) is IdentifierNameSyntax name
            && (name.Identifier.ValueText == "_ENV" || name.Identifier.ValueText == "_G");

        private static bool IsEnvironmentStyle(ExpressionSyntax expression) =>
            IsEnvironmentName(LuaLexicalScope.ReceiverOf(expression))
            && (IsDynamicMember(expression) || LuaLexicalScope.StaticMemberName(expression) == "Style");

        private static bool IsDynamicMember(ExpressionSyntax expression) =>
            expression is ElementAccessExpressionSyntax index
            && !(LuaLexicalScope.WithoutParentheses(index.KeyExpression) is LiteralExpressionSyntax);

        private static ExpressionSyntax Outermost(ExpressionSyntax expression)
        {
            while (expression.Parent is ParenthesizedExpressionSyntax parentheses)
                expression = parentheses;
            return expression;
        }

        private static bool IsPortAccess(ExpressionSyntax access) =>
            LuaLexicalScope.StaticMemberName(access) == "GetPort"
            && LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(access)) is IdentifierNameSyntax owner
            && owner.Identifier.ValueText == "Style";

        private static string PortName(FunctionCallExpressionSyntax call) =>
            call.Argument is ExpressionListFunctionArgumentSyntax args && args.Expressions.Count == 1
            && LuaLexicalScope.WithoutParentheses(args.Expressions[0]) is LiteralExpressionSyntax text
            && text.Kind() == SyntaxKind.StringLiteralExpression ? text.Token.ValueText : null;
    }
}
