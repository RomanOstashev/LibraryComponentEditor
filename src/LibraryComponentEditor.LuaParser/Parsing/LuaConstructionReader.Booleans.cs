using System;
using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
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

        // A Boolean is an independent physical body and can be the root of
        // the same inline method chain as a constructor. Its own source range
        // ends before the first method; subtraction retains exact operand spans
        // and the lexical scope at the declaration for later editing.
        private int AppendBooleanDeclaration(LocalVariableDeclarationStatementSyntax local, string name, string operation,
            ExpressionListFunctionArgumentSyntax arguments, int[] operands, int end = -1) =>
            AddNode(name, operation, ConstructionOutput.Solid, local, operands, Array.Empty<LuaNumber>(),
                consumesInputs: true, booleanArguments: operation == LuaPrimitiveSignatures.SubtractOperation ? arguments : null,
                end: end);

        // Recognize an explicit list of distinct bodies. Keyed/dynamic tables are
        // opaque Lua, never guessed or rewritten as if their members were known.
        private bool TryReadBooleanArguments(string operation, ExpressionListFunctionArgumentSyntax arguments, out int[] inputs)
        {
            inputs = null;
            if (!LuaPrimitiveSignatures.IsBoolean(operation) || IsShadowedStdlGlobal(operation))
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
