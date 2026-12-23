using System;
using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        // A possibly executed write to a global Boolean invalidates its STDL
        // signature even after otherwise independent bodies are declared.
        private readonly HashSet<string> _shadowedBooleanGlobals = new HashSet<string>(StringComparer.Ordinal);

        private bool IsGlobalEnvironmentBinding(SyntaxNode binding, string name) =>
            (name == "_G" || name == "_ENV") && !_locals.Contains(name) && _scope.Value.IsGlobalBinding(binding);

        private bool IsGlobalEnvironmentReceiver(ExpressionSyntax receiver) =>
            LuaLexicalScope.WithoutParentheses(receiver) is IdentifierNameSyntax environment &&
                IsGlobalEnvironmentBinding(environment, environment.Identifier.ValueText);

        private void RecordGlobalBooleanWrite(SyntaxNode binding, string operation)
        {
            if (LuaPrimitiveSignatures.IsBoolean(operation) && _scope.Value.IsGlobalBinding(binding))
                _shadowedBooleanGlobals.Add(operation);
        }

        private void RecordGlobalBooleanMemberWrite(SyntaxNode binding, string environment, string operation)
        {
            if (LuaPrimitiveSignatures.IsBoolean(operation) && IsGlobalEnvironmentBinding(binding, environment))
                _shadowedBooleanGlobals.Add(operation);
        }

        private void RecordBooleanAssignment(AssignmentStatementSyntax assignment)
        {
            foreach (var target in assignment.Variables)
            {
                if (target is IdentifierNameSyntax name)
                    RecordGlobalBooleanWrite(name, name.Identifier.ValueText);
                else if (LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(target)) is IdentifierNameSyntax table)
                    RecordGlobalBooleanMemberWrite(table, table.Identifier.ValueText, LuaLexicalScope.StaticMemberName(target));
            }
        }

        private void RecordBooleanFunctionDeclaration(FunctionDeclarationStatementSyntax declaration)
        {
            if (declaration.Name is SimpleFunctionNameSyntax name)
                RecordGlobalBooleanWrite(name, name.Name.ValueText);
            else if (declaration.Name is MemberFunctionNameSyntax member && member.BaseName is SimpleFunctionNameSyntax table)
                RecordGlobalBooleanMemberWrite(table, table.Name.ValueText, member.Name.ValueText);
            else if (declaration.Name is MethodFunctionNameSyntax method && method.BaseName is SimpleFunctionNameSyntax receiver)
                RecordGlobalBooleanMemberWrite(receiver, receiver.Name.ValueText, method.Name.ValueText);
        }

        // STDL exposes these operations as global functions. A user table
        // may legitimately define a same-named arithmetic or utility method.
        private bool IsStdlBooleanReceiver(ExpressionSyntax receiver, IdentifierNameSyntax directCallee) =>
            receiver == null ? directCallee != null && _scope.Value.IsGlobalBinding(directCallee) :
                IsGlobalEnvironmentReceiver(receiver);

        private void WarnUnsupportedBooleanCall(ExpressionSyntax receiver, IdentifierNameSyntax directCallee, string operation)
        {
            if (LuaPrimitiveSignatures.IsBoolean(operation) && IsStdlBooleanReceiver(receiver, directCallee))
                WarnUnsupportedSolid($"Вызов {operation} находится вне поддерживаемого визуального подмножества Lua. Используйте явно указанные доступные тела и незатенённую функцию STDL.");
        }

        // Recognize an explicit list of distinct bodies. Keyed/dynamic tables are
        // opaque Lua, never guessed or rewritten as if their members were known.
        private bool TryReadBooleanArguments(string operation, ExpressionListFunctionArgumentSyntax arguments, out int[] inputs)
        {
            inputs = null;
            if (!LuaPrimitiveSignatures.IsBoolean(operation) || _locals.Contains("_ENV") || _shadowedBooleanGlobals.Contains(operation))
                return false;
            IEnumerable<ExpressionSyntax> operands = arguments.Expressions;
            if (operation == LuaPrimitiveSignatures.UniteOperation && arguments.Expressions.Count == 1 &&
                arguments.Expressions[0] is TableConstructorExpressionSyntax list)
            {
                if (list.Fields.Any(field => !(field is UnkeyedTableFieldSyntax)))
                    return false;
                operands = list.Fields.Cast<UnkeyedTableFieldSyntax>().Select(field => field.Value);
            }
            else if (arguments.Expressions.Count != 2)
                return false;

            var bindings = new List<int>();
            var roots = new HashSet<int>();
            foreach (var operand in operands)
            {
                if (!TryReadBody(operand, out int input))
                    return false;
                if (!roots.Add(_physicalRoots[input]))
                {
                    WarnUnsupportedSolid($"Операция {operation} ссылается на одно физическое тело несколькими операндами.");
                    return false;
                }
                bindings.Add(input);
            }
            if (!LuaPrimitiveSignatures.ValidBooleanCount(operation, bindings.Count))
                return false;
            inputs = bindings.ToArray();
            return true;
        }
    }
}
