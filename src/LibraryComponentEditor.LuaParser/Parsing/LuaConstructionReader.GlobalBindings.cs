using System;
using System.Collections.Generic;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        // A possibly executed write to a tracked global STDL function invalidates its STDL
        // signature even after otherwise independent bodies are declared.
        private readonly HashSet<string> _shadowedStdlGlobals = new HashSet<string>(StringComparer.Ordinal);

        private static bool TracksGlobal(string operation) =>
            LuaPrimitiveSignatures.IsBoolean(operation) || LuaPrimitiveSignatures.IsCylinder(operation);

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
            if (TracksGlobal(operation) && IsGlobalEnvironmentBinding(binding, environment))
                _shadowedStdlGlobals.Add(operation);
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
