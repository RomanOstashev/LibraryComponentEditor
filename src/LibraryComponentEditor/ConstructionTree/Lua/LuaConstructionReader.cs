using System;
using System.Collections.Generic;
using System.Linq;
using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;
using Loretta.CodeAnalysis.Lua.Syntax;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed class LuaConstructionReader
    {
        private readonly string _text;
        private readonly List<LuaConstruction> _nodes = new List<LuaConstruction>();
        private readonly List<LuaSolidAddition> _additions = new List<LuaSolidAddition>();
        private readonly HashSet<int> _additionArguments = new HashSet<int>();
        private readonly Dictionary<string, int> _bindings = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _locals = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, (int Offset, List<int> Solids)> _geometry =
            new Dictionary<string, (int, List<int>)>(StringComparer.Ordinal);
        private int[] _publishedSolids;
        private int _publicationOffset;
        private int _geometryOffset;
        private int _publicationCount;
        private string _publicationName;
        private bool _hasUnknownEffects;

        internal LuaConstructionReader(string text) => _text = text;

        internal LuaAnalysis Read(CompilationUnitSyntax root)
        {
            foreach (var statement in root.Statements.Statements)
                ReadStatement(statement);
            LuaPublication publication = null;
            if (!_hasUnknownEffects && _publicationCount <= 1 && !_locals.Overlaps(new[] { "CreateBlock", "ModelGeometry", "Style" }))
            {
                var identifiers = root.DescendantTokens().Where(token => token.Kind() == SyntaxKind.IdentifierToken)
                    .Select(token => token.ValueText).Distinct(StringComparer.Ordinal).ToArray();
                var availableSolids = _bindings.Where(pair => _nodes[pair.Value].Output == ConstructionOutput.Solid)
                    .Select(pair => pair.Key).ToArray();
                int publishAt = _publicationName == null ? _text.Length : _publicationOffset;
                // Keep old, interleaved declarations in their original order when extending a hand-edited script.
                bool interleaved = _nodes.Any(node => node.Output == ConstructionOutput.Solid
                    && node.Start >= _geometryOffset && node.Start < publishAt);
                int declareAt = _publicationName == null || interleaved ? publishAt : _geometryOffset;
                publication = new LuaPublication(publishAt, declareAt, _publicationName, identifiers, availableSolids);
            }
            var otherUses = root.DescendantNodes().OfType<IdentifierNameSyntax>()
                .Where(name => !_additionArguments.Contains(name.Span.Start))
                .ToLookup(name => name.Identifier.ValueText, StringComparer.Ordinal);
            var otherReferences = Enumerable.Range(0, _nodes.Count).Where(i => !_nodes[i].IsFragment
                && otherUses[_nodes[i].Name].Any(name => name.Span.Start >= _nodes[i].Start + _nodes[i].Length));
            return new LuaAnalysis(null, _nodes.ToArray(), _publishedSolids, publication, _additions.ToArray(),
                otherReferences.ToArray());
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
            else if (IsGeometryStatement(statement) || statement.Kind() == SyntaxKind.EmptyStatement)
            {
                return;
            }
            else
            {
                // Unknown executable statements can change previously read locals and tables.
                ForgetValues();
                if (statement is AssignmentStatementSyntax assignment)
                    foreach (var name in assignment.Variables.OfType<IdentifierNameSyntax>())
                        Bind(name.Identifier.ValueText);
            }

            AddNode("Фрагмент Lua", null, ConstructionOutput.Auxiliary, statement,
                Array.Empty<int>(), Array.Empty<LuaNumber>());
        }

        private void ForgetValues()
        {
            _hasUnknownEffects = true;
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
                int[] inputs = number.Dependency < 0 ? Array.Empty<int>() : new[] { number.Dependency };
                Bind(name, AddNode(name, "number", ConstructionOutput.Auxiliary, local, inputs, new[] { number }));
                return true;
            }

            if (!(expression is FunctionCallExpressionSyntax call) || !(call.Expression is IdentifierNameSyntax callee)
                || !(call.Argument is ExpressionListFunctionArgumentSyntax arguments))
                return false;

            string operation = callee.Identifier.ValueText;
            if (_locals.Contains(operation))
                return false;
            if (operation == "ModelGeometry" && arguments.Expressions.Count == 0)
            {
                Bind(name, geometryOffset: local.Span.Start);
                return true;
            }

            int count = PrimitiveArgumentCount(operation);
            bool hasPlacement = operation == "CreateBlock" && arguments.Expressions.Count == 4;
            if (count != 0 && (arguments.Expressions.Count == count || hasPlacement))
            {
                var numbers = new LuaNumber[count];
                for (int i = 0; i < count; i++)
                    if (!TryReadNumber(arguments.Expressions[i], out numbers[i]))
                        return false;

                if (hasPlacement)
                {
                    if (!TryReadPlacement(arguments.Expressions[3], out var origin))
                        return false;
                    numbers = numbers.Concat(origin).ToArray();
                }

                int placementOffset = operation == "CreateBlock" && !hasPlacement
                    ? arguments.Expressions[2].Span.End : -1;
                var inputs = numbers.Where(value => value.Dependency >= 0).Select(value => value.Dependency).Distinct().ToArray();
                Bind(name, AddNode(name, operation, ConstructionOutput.Solid, local, inputs, numbers, placementOffset: placementOffset));
                return true;
            }

            if ((operation == "Subtract" || operation == "Unite" || operation == "Intersect")
                && arguments.Expressions.Count == 2
                && TryReadBody(arguments.Expressions[0], out int left)
                && TryReadBody(arguments.Expressions[1], out int right) && left != right)
            {
                Bind(name, AddNode(name, operation, ConstructionOutput.Solid, local,
                    new[] { left, right }, Array.Empty<LuaNumber>(), consumesInputs: true));
                return true;
            }
            return false;
        }

        private int AddNode(string name, string operation, ConstructionOutput output, StatementSyntax statement,
            int[] inputs, LuaNumber[] numbers, bool consumesInputs = false, int placementOffset = -1)
        {
            int index = _nodes.Count;
            _nodes.Add(new LuaConstruction(name, operation, output, statement.Span.Start, statement.Span.Length,
                inputs, numbers, consumesInputs, placementOffset, GetInternalComments(statement)));
            return index;
        }

        private static string[] GetInternalComments(StatementSyntax statement) =>
            statement.DescendantTrivia().Where(trivia => trivia.Span.Start >= statement.Span.Start
                && trivia.Span.End <= statement.Span.End
                && (trivia.Kind() == SyntaxKind.SingleLineCommentTrivia || trivia.Kind() == SyntaxKind.MultiLineCommentTrivia))
                .Select(trivia => trivia.ToString()).ToArray();

        private static int PrimitiveArgumentCount(string operation)
        {
            switch (operation)
            {
                case "CreateBlock": return 3;
                case "CreateSphere": return 1;
                case "CreateRightCircularCylinder": return 2;
                default: return 0;
            }
        }

        private bool TryReadPlacement(ExpressionSyntax expression, out LuaNumber[] origin)
        {
            origin = null;
            return TryReadCall(expression, "Placement3D", out var args)
                && IsAxis(args.Expressions[1], 0, 0, 1)
                && IsAxis(args.Expressions[2], 1, 0, 0)
                && TryReadTriple(args.Expressions[0], "Point3D", out origin);
        }

        private bool IsAxis(ExpressionSyntax expression, double x, double y, double z)
        {
            return TryReadTriple(expression, "Vector3D", out var axis)
                && axis.All(number => number.Dependency < 0)
                && axis[0].Value == x && axis[1].Value == y && axis[2].Value == z;
        }

        private bool TryReadTriple(ExpressionSyntax expression, string function, out LuaNumber[] numbers)
        {
            numbers = null;
            if (!TryReadCall(expression, function, out var args))
                return false;

            var values = new LuaNumber[3];
            for (int i = 0; i < values.Length; i++)
                if (!TryReadNumber(args.Expressions[i], out values[i]))
                    return false;

            numbers = values;
            return true;
        }

        private bool TryReadCall(ExpressionSyntax expression, string function, out ExpressionListFunctionArgumentSyntax args)
        {
            args = null;
            if (_locals.Contains(function)
                || !(expression is FunctionCallExpressionSyntax call)
                || !(call.Expression is IdentifierNameSyntax name) || name.Identifier.ValueText != function
                || !(call.Argument is ExpressionListFunctionArgumentSyntax arguments) || arguments.Expressions.Count != 3)
                return false;
            args = arguments;
            return true;
        }

        private bool TryReadNumber(ExpressionSyntax expression, out LuaNumber number)
        {
            if (expression is IdentifierNameSyntax name
                && _bindings.TryGetValue(name.Identifier.ValueText, out int dependency)
                && _nodes[dependency].Operation == "number")
            {
                number = new LuaNumber(_nodes[dependency].Numbers[0].Value, -1, 0, dependency);
                return true;
            }

            bool negative = expression is UnaryExpressionSyntax minus && minus.Kind() == SyntaxKind.UnaryMinusExpression;
            var operand = negative ? ((UnaryExpressionSyntax)expression).Operand : expression;
            if (operand is LiteralExpressionSyntax literal && literal.Kind() == SyntaxKind.NumericalLiteralExpression)
            {
                var value = literal.Token.Value;
                if (value is long || value is ulong || value is double || value is int)
                {
                    double numeric = Convert.ToDouble(value);
                    if (!double.IsNaN(numeric) && !double.IsInfinity(numeric))
                    {
                        // A comment within a signed literal must survive; leave such a field read-only.
                        int start = expression.Span.Start, length = expression.Span.Length;
                        bool editable = !negative || !_text.Substring(start, length).Contains("--");
                        number = new LuaNumber(negative ? -numeric : numeric, editable ? start : -1, editable ? length : 0);
                        return true;
                    }
                }
            }

            number = null;
            return false;
        }

        private bool TryReadBody(ExpressionSyntax expression, out int body)
        {
            body = -1;
            return expression is IdentifierNameSyntax name && _bindings.TryGetValue(name.Identifier.ValueText, out body)
                && _nodes[body].Output == ConstructionOutput.Solid;
        }

        private bool IsGeometryStatement(StatementSyntax statement)
        {
            if (!(statement is ExpressionStatementSyntax command))
                return false;
            if (command.Expression is MethodCallExpressionSyntax method && method.Expression is IdentifierNameSyntax model
                && _geometry.TryGetValue(model.Identifier.ValueText, out var bucket) && method.Identifier.ValueText == "AddSolid"
                && method.Argument is ExpressionListFunctionArgumentSyntax add && add.Expressions.Count == 1
                && TryReadBody(add.Expressions[0], out int body))
            {
                bucket.Solids.Add(body);
                var entry = _nodes[body];
                var visibleInputs = entry.ConsumesInputs
                    ? entry.Inputs.Where(input => _bindings.TryGetValue(_nodes[input].Name, out int visible)
                        && visible == input).ToArray()
                    : Array.Empty<int>();
                _additions.Add(new LuaSolidAddition(body, bucket.Offset, model.Identifier.ValueText,
                    statement.Span.Start, statement.Span.Length, visibleInputs, GetInternalComments(statement)));
                _additionArguments.Add(add.Expressions[0].Span.Start);
                return true;
            }

            if (command.Expression is FunctionCallExpressionSyntax call
                && call.Expression is MemberAccessExpressionSyntax access && access.MemberName.ValueText == "SetDetailedGeometry"
                && access.Expression is IdentifierNameSyntax style && style.Identifier.ValueText == "Style" && !_locals.Contains("Style")
                && call.Argument is ExpressionListFunctionArgumentSyntax args && args.Expressions.Count == 1
                && args.Expressions[0] is IdentifierNameSyntax argument
                && _geometry.TryGetValue(argument.Identifier.ValueText, out var published))
            {
                _publicationCount++;
                _publishedSolids = published.Solids.Distinct().ToArray();
                _geometryOffset = published.Offset;
                _publicationName = argument.Identifier.ValueText;
                _publicationOffset = statement.Span.Start;
                return true;
            }

            return false;
        }
    }
}
