using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionReader
    {
        private void BindGlobalBooleanMember(string table, string member)
        {
            if ((table == "_G" || table == "_ENV") && !_locals.Contains(table) && LuaPrimitiveSignatures.IsBoolean(member))
                Bind(member);
        }

        // A syntactically valid Boolean can be outside the visual subset (e.g.
        // variable/keyed operand tables, nested expressions or shadowed callees).
        // Unknown-effect fragments must not make previously read inputs look like
        // the actual published result. Do not execute or reinterpret the fragment.
        private void WarnUnsupportedBooleanCalls(StatementSyntax statement)
        {
            // Defining a function is not executing its body. Only inspect the
            // executable fragment outside deferred function bodies.
            if (statement is LocalFunctionDeclarationStatementSyntax || statement is FunctionDeclarationStatementSyntax)
                return;
            foreach (var node in statement.DescendantNodes(node => !(node is AnonymousFunctionExpressionSyntax) &&
                !(node is LocalFunctionDeclarationStatementSyntax) && !(node is FunctionDeclarationStatementSyntax)))
            {
                string operation = null;
                if (node is FunctionCallExpressionSyntax call)
                {
                    var callee = LuaLexicalScope.WithoutParentheses(call.Expression);
                    operation = callee is IdentifierNameSyntax name ? name.Identifier.ValueText
                        : LuaLexicalScope.StaticMemberName(callee);
                }
                else if (node is MethodCallExpressionSyntax method)
                    operation = method.Identifier.ValueText;

                if (!LuaPrimitiveSignatures.IsBoolean(operation))
                    continue;

                WarnUnsupportedSolid($"Вызов {operation} находится вне поддерживаемого визуального подмножества Lua. Используйте явно указанные доступные тела и незатенённую функцию STDL.");
                return;
            }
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
