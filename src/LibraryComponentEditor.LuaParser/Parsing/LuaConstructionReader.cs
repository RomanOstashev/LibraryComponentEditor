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
        private readonly string _text;
        private readonly List<LuaConstruction> _nodes = new List<LuaConstruction>();
        private readonly Dictionary<string, int> _bindings = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _locals = new HashSet<string>(StringComparer.Ordinal);
        private bool _hasUnknownEffects;
        private int _parameterScopeOffset;
        private bool _startParameterScope = true;
        private LuaStyleReferences _style;
        private Lazy<LuaLexicalScope> _scope;

        internal LuaConstructionReader(string text) => _text = text;

        internal LuaAnalysis Read(CompilationUnitSyntax root)
        {
            _scope = new Lazy<LuaLexicalScope>(() => new LuaLexicalScope(root));
            _style = new LuaStyleReferences(root, _text, _scope);
            foreach (var statement in root.Statements.Statements)
            {
                if (_startParameterScope)
                {
                    _parameterScopeOffset = statement.Span.Start;
                    _startParameterScope = false;
                }
                ReadStatement(statement);
            }
            var publication = ReadPublication();
            var identifiers = root.DescendantTokens().Where(token => token.Kind() == SyntaxKind.IdentifierToken)
                .Select(token => token.ValueText).Distinct(StringComparer.Ordinal).ToArray();
            var parameterLocals = new HashSet<int>(_nodes.Where(node => node.IsParameterLocal).Select(node => node.Start));
            int offset = root.Statements.Statements.SkipWhile(statement => parameterLocals.Contains(statement.Span.Start))
                .FirstOrDefault()?.Span.Start ?? _text.Length;
            var otherUses = root.DescendantNodes().OfType<IdentifierNameSyntax>()
                .Where(name => !_additionArguments.Contains(name.Span.Start))
                .ToLookup(name => name.Identifier.ValueText, StringComparer.Ordinal);
            var otherReferences = Enumerable.Range(0, _nodes.Count).Where(i => !_nodes[i].IsFragment
                && otherUses[_nodes[i].SolidName].Any(name => name.Span.Start >= _nodes[i].Start + _nodes[i].Length));
            return new LuaAnalysis(null, _nodes.ToArray(), _publishedSolids, publication, _additions.ToArray(),
                otherReferences.ToArray(), _style.References, identifiers, offset, ReadLocalReferences(root, parameterLocals), ReadPresentationFeatures(root, _scope),
                _portPlacements.ToArray(), ReadOtherPortReferences(root), _pipeConnections.ToArray(), _visualizationDiagnostic);
        }

        private int[][] ReadLocalReferences(CompilationUnitSyntax root, HashSet<int> parameterLocals)
        {
            if (parameterLocals.Count == 0)
                return null;

            var declarations = root.Statements.Statements.OfType<LocalVariableDeclarationStatementSyntax>()
                .Where(local => parameterLocals.Contains(local.Span.Start))
                .ToDictionary(local => local.Span.Start, local => local.Names[0].IdentifierName);
            return _nodes.Select(node =>
            {
                if (!declarations.TryGetValue(node.Start, out var declaration))
                    return Array.Empty<int>();

                var variable = _style.FindVariable(declaration);
                return variable == null ? Array.Empty<int>() : variable.ReadLocations.Concat(variable.WriteLocations)
                    .OfType<IdentifierNameSyntax>().Select(reference => reference.Span.Start)
                    .Append(declaration.Span.Start).Distinct().ToArray();
            }).ToArray();
        }

        private void ReadStatement(StatementSyntax statement)
        {
            if (statement is LocalVariableDeclarationStatementSyntax local)
            {
                if (TryReadDeclaration(local))
                    return;

                if (local.EqualsValues != null && local.EqualsValues.Values.Any(HasEffects))
                    ForgetValues();
                foreach (var name in local.Names)
                    Bind(name.IdentifierName.Identifier.ValueText);
            }
            else if (statement is LocalFunctionDeclarationStatementSyntax function)
            {
                Bind(function.Name.Identifier.ValueText);
            }
            else if (statement is FunctionDeclarationStatementSyntax global && global.Name is SimpleFunctionNameSyntax simple)
            {
                Bind(simple.Name.ValueText);
            }
            else if (TryReadPipeConnection(statement) || TryReadPortPlacement(statement) || TryReadGeometryStatement(statement) || statement.Kind() == SyntaxKind.EmptyStatement)
            {
                return;
            }
            else
            {
                // Unknown executable statements can change previously read locals and tables.
                ForgetValues();
                if (statement is AssignmentStatementSyntax assignment)
                    foreach (var variable in assignment.Variables)
                    {
                        if (variable is IdentifierNameSyntax name)
                            Bind(name.Identifier.ValueText);
                        else if (LuaLexicalScope.ReceiverOf(variable) is IdentifierNameSyntax table)
                            BindGlobalBooleanMember(table.Identifier.ValueText, LuaLexicalScope.StaticMemberName(variable));
                    }
                else if (statement is FunctionDeclarationStatementSyntax declaration &&
                    declaration.Name is MemberFunctionNameSyntax member && member.BaseName is SimpleFunctionNameSyntax tableName)
                    BindGlobalBooleanMember(tableName.Name.ValueText, member.Name.ValueText);
            }

            WarnUnsupportedBooleanCalls(statement);
            AddNode("Фрагмент Lua", null, ConstructionOutput.Auxiliary, statement,
                Array.Empty<int>(), Array.Empty<LuaNumber>());
        }

        private void BindGlobalBooleanMember(string table, string member)
        {
            if ((table == "_G" || table == "_ENV") && !_locals.Contains(table) && LuaPrimitiveSignatures.IsBoolean(member))
                Bind(member);
        }

        private void ForgetValues()
        {
            _hasUnknownEffects = true;
            _startParameterScope = true;
            _bindings.Clear();
            _geometry.Clear();
        }

        private static bool HasEffects(ExpressionSyntax expression) =>
            !(expression is LiteralExpressionSyntax) && !(expression is IdentifierNameSyntax);

        private void Bind(string name, int node = -1, int geometryOffset = -1)
        {
            _locals.Add(name);
            _bindings.Remove(name);
            _geometry.Remove(name);
            if (node >= 0)
                _bindings.Add(name, node);
            if (geometryOffset >= 0)
                _geometry.Add(name, (geometryOffset, new List<int>()));
        }

        private bool TryReadDeclaration(LocalVariableDeclarationStatementSyntax local)
        {
            if (local.Names.Count != 1 || local.EqualsValues == null || local.EqualsValues.Values.Count != 1
                || local.Names[0].Attribute?.Identifier.ValueText == "close")
                return false;

            string name = local.Names[0].IdentifierName.Identifier.ValueText;
            var expression = local.EqualsValues.Values[0];
            if (TryReadNumber(expression, out var number))
            {
                int[] inputs = Dependencies(new[] { number });
                Bind(name, AddNode(name, "number", ConstructionOutput.Auxiliary, local, inputs, new[] { number }));
                return true;
            }

            if (_style.IsTableDeclaration(expression) || _style.IsGroupDeclaration(expression))
            {
                Bind(name);
                return true;
            }

            if (TryReadInlineTransforms(local, name, expression))
                return true;

            if (TryReadDerivedSolid(expression, out string derivative, out int input, out var argumentsInOperation))
            {
                var inputs = new[] { input }.Concat(Dependencies(argumentsInOperation)).ToArray();
                Bind(name, AddNode(name, derivative, ConstructionOutput.Solid, local, inputs, argumentsInOperation,
                    consumesInputs: LuaPrimitiveSignatures.IsTransform(derivative)));
                return true;
            }

            if (!TryReadSimpleCall(expression, out string operation, out var arguments))
                return false;
            if (operation == "ModelGeometry" && arguments.Expressions.Count == 0)
            {
                Bind(name, geometryOffset: local.Span.Start);
                return true;
            }

            if (TryReadPrimitiveArguments(operation, arguments, out var numbers, out int placementOffset))
            {
                Bind(name, AddNode(name, operation, ConstructionOutput.Solid, local, Dependencies(numbers), numbers, placementOffset: placementOffset));
                return true;
            }

            if (TryReadBooleanArguments(operation, arguments, out var operands))
            {
                Bind(name, AddNode(name, operation, ConstructionOutput.Solid, local,
                    operands, Array.Empty<LuaNumber>(), consumesInputs: true, booleanArguments:
                        operation == LuaPrimitiveSignatures.SubtractOperation ? arguments : null));
                return true;
            }
            return false;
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

        private bool TryReadPrimitiveArguments(string operation, ExpressionListFunctionArgumentSyntax arguments,
            out LuaNumber[] numbers, out int placementOffset)
        {
            numbers = null;
            placementOffset = -1;
            int count = LuaPrimitiveSignatures.Dimensions(operation).Count;
            bool editablePlacement = LuaPrimitiveSignatures.HasEditablePlacement(operation);
            bool hasPlacement = editablePlacement && arguments.Expressions.Count == count + 1;
            if (count == 0 || arguments.Expressions.Count != count && !hasPlacement
                || !TryReadNumbers(arguments, count, out numbers))
                return false;

            if (hasPlacement)
            {
                if (!TryReadPlacement(arguments.Expressions[count], out var origin))
                    return false;
                numbers = numbers.Concat(origin).ToArray();
            }
            else if (editablePlacement)
                placementOffset = arguments.Expressions[count - 1].Span.End;

            return true;
        }

        private static int[] Dependencies(IEnumerable<LuaNumber> numbers) =>
            numbers.SelectMany(number => number.Leaves).Where(value => value.Dependency >= 0)
                .Select(value => value.Dependency).Distinct().ToArray();

        private int AddNode(string name, string operation, ConstructionOutput output, StatementSyntax statement,
            int[] inputs, LuaNumber[] numbers, bool consumesInputs = false, int placementOffset = -1, ExpressionListFunctionArgumentSyntax booleanArguments = null)
        {
            return AppendConstruction(new LuaConstruction(name, operation, output, statement.Span.Start, statement.Span.Length,
                inputs, numbers, consumesInputs, placementOffset, GetInternalComments(statement), _parameterScopeOffset,
                visibleBodies: booleanArguments == null ? null : _bindings.Values.Where(IsCurrentPhysicalBody).Distinct().ToArray(),
                operandOffsets: booleanArguments?.Expressions.Select(operand => operand.Span.Start).ToArray(),
                operandLengths: booleanArguments?.Expressions.Select(operand => operand.Span.Length).ToArray()));
        }

        // Every recognized solid, including synthetic inline transform nodes,
        // participates in the same mutable-body identity tracking.
        private int AppendConstruction(LuaConstruction node)
        {
            int index = _nodes.Count;
            _nodes.Add(node);
            if (node.Output == ConstructionOutput.Solid)
                RegisterSolid(index);
            return index;
        }

        private static string[] GetInternalComments(LuaSyntaxNode node, int start = -1) =>
            node.DescendantTrivia().Where(trivia => trivia.Span.Start >= (start < 0 ? node.Span.Start : start)
                && trivia.Span.End <= node.Span.End
                && (trivia.Kind() == SyntaxKind.SingleLineCommentTrivia || trivia.Kind() == SyntaxKind.MultiLineCommentTrivia))
                .Select(trivia => trivia.ToString()).ToArray();

    }
}
