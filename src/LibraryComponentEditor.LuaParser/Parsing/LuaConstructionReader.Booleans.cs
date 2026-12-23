using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private bool IsUnshadowedEnvironmentName(string name) =>
            (name == "_G" || name == "_ENV") && !_locals.Contains(name);

        private void BindGlobalBooleanMember(string table, string member)
        {
            if (IsUnshadowedEnvironmentName(table) && LuaPrimitiveSignatures.IsBoolean(member))
                Bind(member);
        }

        // STDL exposes these operations as global functions. A user table
        // may legitimately define a same-named arithmetic or utility method.
        private bool IsStdlBooleanReceiver(ExpressionSyntax receiver) =>
            receiver == null || LuaLexicalScope.WithoutParentheses(receiver) is IdentifierNameSyntax environment &&
                IsUnshadowedEnvironmentName(environment.Identifier.ValueText) &&
                _scope.Value.FindVariable(environment)?.Kind == VariableKind.Global;

        private void WarnUnsupportedBooleanCall(ExpressionSyntax receiver, string operation)
        {
            if (LuaPrimitiveSignatures.IsBoolean(operation) && IsStdlBooleanReceiver(receiver))
                WarnUnsupportedSolid($"Вызов {operation} находится вне поддерживаемого визуального подмножества Lua. Используйте явно указанные доступные тела и незатенённую функцию STDL.");
        }

        // Recognize an explicit list of distinct bodies. Keyed/dynamic tables are
        // opaque Lua, never guessed or rewritten as if their members were known.
        private bool TryReadBooleanArguments(string operation, ExpressionListFunctionArgumentSyntax arguments, out int[] inputs)
        {
            inputs = null;
            if (!LuaPrimitiveSignatures.IsBoolean(operation) || _locals.Contains("_ENV"))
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
