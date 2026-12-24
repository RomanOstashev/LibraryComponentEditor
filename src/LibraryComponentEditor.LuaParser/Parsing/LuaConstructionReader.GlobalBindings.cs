using System;
using System.Collections.Generic;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        // A possibly executed write to a tracked global STDL function invalidates its STDL
        // signature even after otherwise independent bodies are declared.
        private readonly HashSet<string> _shadowedStdlGlobals = new HashSet<string>(StringComparer.Ordinal);

        private static bool TracksGlobal(string operation) =>
            LuaPrimitiveSignatures.IsBoolean(operation) || LuaPrimitiveSignatures.IsCylinder(operation) || operation == "rawset";

        private bool IsShadowedStdlGlobal(string operation) =>
            _locals.Contains("_ENV") || _shadowedStdlGlobals.Contains("_ENV") || _shadowedStdlGlobals.Contains(operation);

        private bool IsGlobalEnvironmentBinding(SyntaxNode binding, string name) =>
            (name == "_G" || name == "_ENV") && !_locals.Contains(name) && _scope.Value.IsGlobalBinding(binding);

        private bool IsGlobalEnvironmentReceiver(ExpressionSyntax receiver) =>
            LuaLexicalScope.WithoutParentheses(receiver) is IdentifierNameSyntax environment &&
                IsGlobalEnvironmentBinding(environment, environment.Identifier.ValueText);

        private void RecordGlobalStdlWrite(SyntaxNode binding, string operation)
        {
            if ((TracksGlobal(operation) || operation == "_ENV") && _scope.Value.IsGlobalBinding(binding))
                _shadowedStdlGlobals.Add(operation);
        }

        private void RecordGlobalStdlMemberWrite(SyntaxNode binding, string environment, string operation)
        {
            if (IsGlobalEnvironmentBinding(binding, environment))
                RecordEnvironmentMemberWrite(operation);
        }

        private void RecordEnvironmentMemberWrite(string operation)
        {
            // An unresolvable key could replace any built-in. Keep the source
            // saveable but stop pretending subsequent calls are known STDL.
            if (operation == null || operation == "_ENV")
                _shadowedStdlGlobals.Add("_ENV");
            else if (TracksGlobal(operation))
                _shadowedStdlGlobals.Add(operation);
        }

        private bool TryRawSetEnvironment(FunctionCallExpressionSyntax call, out ExpressionListFunctionArgumentSyntax arguments)
        {
            arguments = call.Argument as ExpressionListFunctionArgumentSyntax;
            return LuaLexicalScope.WithoutParentheses(call.Expression) is IdentifierNameSyntax name
                && name.Identifier.ValueText == "rawset" && _scope.Value.IsGlobalBinding(name)
                && !_locals.Contains("rawset") && !IsShadowedStdlGlobal("rawset")
                && arguments?.Expressions.Count == 3 && IsGlobalEnvironmentReceiver(arguments.Expressions[0]);
        }

        private void RecordRawSet(FunctionCallExpressionSyntax call)
        {
            if (TryRawSetEnvironment(call, out var arguments))
            {
                var key = LuaLexicalScope.WithoutParentheses(arguments.Expressions[1]) as LiteralExpressionSyntax;
                RecordEnvironmentMemberWrite(key?.Kind() == SyntaxKind.StringLiteralExpression ? key.Token.ValueText : null);
            }
        }

        private void RecordEnvironmentEscape(IdentifierNameSyntax name)
        {
            if (!IsGlobalEnvironmentBinding(name, name.Identifier.ValueText))
                return;
            ExpressionSyntax receiver = name;
            while (receiver.Parent is ParenthesizedExpressionSyntax parentheses)
                receiver = parentheses;
            if (receiver.Parent is ExpressionSyntax access && LuaLexicalScope.ReceiverOf(access) == receiver)
                return; // A member access is handled at the assignment, if any.
            if (receiver.Parent is ExpressionListFunctionArgumentSyntax args &&
                args.Parent is FunctionCallExpressionSyntax call &&
                TryRawSetEnvironment(call, out _) && args.Expressions[0] == receiver)
                return; // The direct built-in rawset write is classified separately.
            // Passing or aliasing the global environment itself means later writes
            // are no longer provably directed at a known member. Do not execute Lua.
            _shadowedStdlGlobals.Add("_ENV");
        }

        private void RecordStdlAssignment(AssignmentStatementSyntax assignment)
        {
            foreach (var target in assignment.Variables)
            {
                if (target is IdentifierNameSyntax name)
                    RecordGlobalStdlWrite(name, name.Identifier.ValueText);
                else if (LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(target)) is IdentifierNameSyntax table)
                    RecordGlobalStdlMemberWrite(table, table.Identifier.ValueText, LuaLexicalScope.StaticMemberName(target));
            }
        }

        private void RecordStdlFunctionDeclaration(FunctionDeclarationStatementSyntax declaration)
        {
            if (declaration.Name is SimpleFunctionNameSyntax name)
                RecordGlobalStdlWrite(name, name.Name.ValueText);
            else if (declaration.Name is MemberFunctionNameSyntax member && member.BaseName is SimpleFunctionNameSyntax table)
                RecordGlobalStdlMemberWrite(table, table.Name.ValueText, member.Name.ValueText);
            else if (declaration.Name is MethodFunctionNameSyntax method && method.BaseName is SimpleFunctionNameSyntax receiver)
                RecordGlobalStdlMemberWrite(receiver, receiver.Name.ValueText, method.Name.ValueText);
        }
    }
}
