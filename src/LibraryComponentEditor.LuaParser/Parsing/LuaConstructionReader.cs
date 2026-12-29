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
                _portPlacements.ToArray(), ReadOtherPortReferences(root), _pipeConnections.ToArray(), _visualizationDiagnostic ?? _opaqueMutableReadDiagnostic, _style.UnresolvedGroups);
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

                InspectUnsupportedFragment(statement);
                if (local.EqualsValues != null && local.EqualsValues.Values.Any(HasEffects))
                    ForgetValues();
                foreach (var name in local.Names)
                    Bind(name.IdentifierName.Identifier.ValueText);
            }
            else if (statement is LocalFunctionDeclarationStatementSyntax function)
            {
                RecordDeferredEffects(function);
                Bind(function.Name.Identifier.ValueText);
            }
            else if (statement is FunctionDeclarationStatementSyntax global && global.Name is SimpleFunctionNameSyntax simple)
            {
                InspectUnsupportedFragment(statement);
                Bind(simple.Name.ValueText);
            }
            else if (TryReadPipeConnection(statement) || TryReadPortPlacement(statement) || TryReadGeometryStatement(statement) || TryReadTangentEdgesStatement(statement) || statement.Kind() == SyntaxKind.EmptyStatement)
            {
                return;
            }
            else
            {
                // Unknown executable statements can change previously read locals and tables.
                InspectUnsupportedFragment(statement);
                ForgetValues();
                if (statement is AssignmentStatementSyntax assignment)
                    foreach (var variable in assignment.Variables.OfType<IdentifierNameSyntax>())
                        Bind(variable.Identifier.ValueText);
            }

            AddNode("Фрагмент Lua", null, ConstructionOutput.Auxiliary, statement,
                Array.Empty<int>(), Array.Empty<LuaNumber>());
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

        private void Bind(string name, int node = -1)
        {
            _locals.Add(name);
            _bindings.Remove(name);
            if (node >= 0)
                _bindings.Add(name, node);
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

            if (TryReadPlacementClone(expression, out int basisInput))
            {
                Bind(name, AddNode(name, LuaPrimitiveSignatures.CloneOperation, ConstructionOutput.Auxiliary, local,
                    new[] { basisInput }, Array.Empty<LuaNumber>()));
                return true;
            }

            if (TryReadDerivedSolid(expression, out string derivative, out int input, out var argumentsInOperation, out var transformBasis))
            {
                var inputs = new[] { input }.Concat(PrimitiveDependencies(argumentsInOperation, transformBasis)).ToArray();
                Bind(name, AddNode(name, derivative, ConstructionOutput.Solid, local, inputs, argumentsInOperation,
                    consumesInputs: LuaPrimitiveSignatures.IsTransform(derivative), placementReference: transformBasis.Reference,
                    placementArgumentOffset: transformBasis.Offset, placementArgumentLength: transformBasis.Length));
                return true;
            }

            if (!TryReadSimpleCall(expression, out string operation, out var arguments))
                return false;
            if (operation == "ModelGeometry" && arguments.Expressions.Count == 0)
            {
                if (IsShadowedStdlGlobal(operation))
                {
                    WarnUnsupportedSolid("Вызов ModelGeometry может ссылаться на переопределённую функцию Lua.");
                    return false;
                }
                return BindGeometry(local.Names[0].IdentifierName, local.Span.Start);
            }

            if (operation == LuaPrimitiveSignatures.PlacementOperation && TryReadPlacementArguments(expression, out var basis))
            {
                Bind(name, AddNode(name, operation, ConstructionOutput.Auxiliary, local, Dependencies(basis), basis));
                return true;
            }

            if (TryReadPrimitiveArguments(operation, arguments, out var numbers, out int placementOffset, out var placement))
            {
                Bind(name, AddNode(name, operation, ConstructionOutput.Solid, local, PrimitiveDependencies(numbers, placement), numbers, placementOffset: placementOffset, primitiveCallOffset: expression.Span.Start,
                    prismTableOffset: operation == LuaPrimitiveSignatures.PrismOperation ? arguments.Expressions[0].Span.Start : -1,
                    prismTableLength: operation == LuaPrimitiveSignatures.PrismOperation ? arguments.Expressions[0].Span.Length : 0,
                    placementReference: placement.Reference, placementArgumentOffset: placement.Offset, placementArgumentLength: placement.Length));
                return true;
            }

            if (TryReadBooleanArguments(operation, arguments, out var operands))
            {
                Bind(name, AppendBooleanDeclaration(local, name, operation, arguments, operands));
                return true;
            }
            return false;
        }

        private bool TryReadPrimitiveArguments(string operation, ExpressionListFunctionArgumentSyntax arguments,
            out LuaNumber[] numbers, out int placementOffset, out PlacementArgument placement)
        {
            numbers = null;
            placementOffset = -1;
            placement = PlacementArgument.None;
            if (GuardsPrimitiveGlobal(operation) && IsShadowedStdlGlobal(operation))
            {
                WarnUnsupportedSolid($"Вызов {operation} может ссылаться на переопределённую функцию Lua. Используйте незатенённую функцию STDL.");
                return false;
            }
            if (operation == LuaPrimitiveSignatures.PrismOperation)
                return TryReadPrismArguments(arguments, out numbers, out placementOffset, out placement);
            int count = LuaPrimitiveSignatures.Dimensions(operation).Count;
            bool editablePlacement = LuaPrimitiveSignatures.HasEditablePlacement(operation);
            bool hasPlacement = editablePlacement && arguments.Expressions.Count == count + 1;
            if (count == 0 || arguments.Expressions.Count != count && !hasPlacement
                || !TryReadNumbers(arguments, count, out numbers))
                return false;

            if (hasPlacement)
            {
                bool resolved = LuaPrimitiveSignatures.UsesCenterPoint(operation)
                    ? TryReadTriple(arguments.Expressions[count], "Point3D", out var origin)
                    : TryReadPrimitivePlacement(arguments.Expressions[count], out origin, out placement);
                if (!resolved)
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
            int[] inputs, LuaNumber[] numbers, bool consumesInputs = false, int placementOffset = -1, ExpressionListFunctionArgumentSyntax booleanArguments = null, int primitiveCallOffset = -1, int prismTableOffset = -1, int prismTableLength = 0, int placementReference = -1, int placementArgumentOffset = -1, int placementArgumentLength = 0, int end = -1)
        {
            int statementEnd = end < 0 ? statement.Span.End : end;
            return AppendConstruction(new LuaConstruction(name, operation, output, statement.Span.Start, statementEnd - statement.Span.Start,
                inputs, numbers, consumesInputs, placementOffset, GetInternalComments(statement, end: statementEnd), _parameterScopeOffset,
                visibleBodies: booleanArguments == null ? null : _bindings.Values.Where(IsCurrentPhysicalBody).Distinct().ToArray(),
                operandOffsets: booleanArguments?.Expressions.Select(operand => operand.Span.Start).ToArray(),
                operandLengths: booleanArguments?.Expressions.Select(operand => operand.Span.Length).ToArray(), primitiveCallOffset: primitiveCallOffset, prismTableOffset: prismTableOffset, prismTableLength: prismTableLength, placementReference: placementReference, placementArgumentOffset: placementArgumentOffset, placementArgumentLength: placementArgumentLength,
                visiblePlacements: output == ConstructionOutput.Solid ? VisiblePlacementBindings() : null));
        }

        // Every recognized solid, including synthetic inline transform nodes,
        // participates in the same mutable-body identity tracking.
        private int AppendConstruction(LuaConstruction node)
        {
            int index = _nodes.Count;
            _nodes.Add(node);
            if (node.Output == ConstructionOutput.Solid)
                RegisterSolid(index);
            if ((node.Output == ConstructionOutput.Solid || node.IsBasis) && node.InlineOrdinal == 0)
                RegisterMutableDeclaration(node);
            return index;
        }

        private static string[] GetInternalComments(LuaSyntaxNode node, int start = -1, int end = -1) =>
            node.DescendantTrivia().Where(trivia => trivia.Span.Start >= (start < 0 ? node.Span.Start : start)
                && trivia.Span.End <= (end < 0 ? node.Span.End : end)
                && (trivia.Kind() == SyntaxKind.SingleLineCommentTrivia || trivia.Kind() == SyntaxKind.MultiLineCommentTrivia))
                .Select(trivia => trivia.ToString()).ToArray();

    }
}
