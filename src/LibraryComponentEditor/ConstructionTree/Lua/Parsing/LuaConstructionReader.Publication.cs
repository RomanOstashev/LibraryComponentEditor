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
        private readonly List<LuaSolidAddition> _additions = new List<LuaSolidAddition>();
        private readonly HashSet<int> _additionArguments = new HashSet<int>();
        private readonly Dictionary<string, (int Offset, List<int> Solids)> _geometry =
            new Dictionary<string, (int, List<int>)>(StringComparer.Ordinal);
        private int[] _publishedSolids;
        private int _publicationOffset;
        private int _geometryOffset;
        private int _publicationCount;
        private string _publicationName;

        private LuaPublication ReadPublication(CompilationUnitSyntax root)
        {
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
                return new LuaPublication(publishAt, declareAt, _publicationName, identifiers, availableSolids);
            }
            return null;
        }

        private bool TryReadGeometryStatement(StatementSyntax statement)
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
