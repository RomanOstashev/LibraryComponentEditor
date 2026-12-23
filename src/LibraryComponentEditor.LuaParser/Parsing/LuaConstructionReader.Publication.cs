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
        // A known geometry name can survive an opaque effect even when the
        // bucket's contents cannot. A subsequent unresolved AddSolid is not
        // evidence that every previously recognized primitive is published.
        private readonly HashSet<string> _knownGeometryNames = new HashSet<string>(StringComparer.Ordinal);
        private string _unresolvedPublication;
        private int[] _publishedSolids;
        private int _publicationOffset;
        private int _geometryOffset;
        private int _publicationCount;
        private string _publicationName;

        private LuaPublication ReadPublication()
        {
            if (_unresolvedPublication != null)
                WarnUnsupportedSolid(_unresolvedPublication);
            if (!_hasUnknownEffects && _publicationCount <= 1 && !_locals.Overlaps(new[] { "CreateBlock", "ModelGeometry", "Style" }))
            {
                var availableSolids = _bindings.Where(pair => IsCurrentPhysicalBody(pair.Value))
                    .Select(pair => pair.Key).ToArray();
                int publishAt = _publicationName == null ? _text.Length : _publicationOffset;
                // Keep old, interleaved declarations in their original order when extending a hand-edited script.
                bool interleaved = _nodes.Any(node => node.Output == ConstructionOutput.Solid
                    && node.Start >= _geometryOffset && node.Start < publishAt);
                int declareAt = _publicationName == null || interleaved ? publishAt : _geometryOffset;
                return new LuaPublication(publishAt, declareAt, _publicationName, availableSolids, _geometryOffset, _locals.ToArray());
            }
            return null;
        }

        // Only called for statements the static reader could not represent.
        // Do not infer publication from unrelated functions or from bare
        // primitive declarations. An independent, later recognized publication
        // can replace an earlier unknown geometry.
        private void NoteUnresolvedGeometryCalls(StatementSyntax statement)
        {
            if (statement is LocalFunctionDeclarationStatementSyntax || statement is FunctionDeclarationStatementSyntax)
                return;
            foreach (var node in statement.DescendantNodes(node => !(node is AnonymousFunctionExpressionSyntax) &&
                !(node is LocalFunctionDeclarationStatementSyntax) && !(node is FunctionDeclarationStatementSyntax)))
            {
                if (node is MethodCallExpressionSyntax method)
                    NoteUnresolvedGeometryCall(method.Expression, method.Identifier.ValueText);
                else if (node is FunctionCallExpressionSyntax call)
                {
                    var callee = LuaLexicalScope.WithoutParentheses(call.Expression);
                    NoteUnresolvedGeometryCall(LuaLexicalScope.ReceiverOf(callee), LuaLexicalScope.StaticMemberName(callee));
                }
            }
        }

        private void NoteUnresolvedGeometryCall(ExpressionSyntax receiver, string member)
        {
            receiver = LuaLexicalScope.WithoutParentheses(receiver);
            if (member == "AddSolid" && receiver is IdentifierNameSyntax model &&
                _knownGeometryNames.Contains(model.Identifier.ValueText))
                _unresolvedPublication = $"Не удалось распознать AddSolid для геометрии «{model.Identifier.ValueText}». Состав опубликованных тел неизвестен.";
            else if (member == "AddSolid" && TryReadSimpleCall(receiver, out string constructor, out var args) &&
                constructor == "ModelGeometry" && args.Expressions.Count == 0)
                _unresolvedPublication = "Не удалось распознать AddSolid для ModelGeometry. Состав опубликованных тел неизвестен.";
            else if (member == "SetDetailedGeometry" && IsStyleReceiver(receiver))
                _unresolvedPublication = "Не удалось распознать состав геометрии в Style.SetDetailedGeometry. Состав опубликованных тел неизвестен.";
        }

        private static bool IsStyleReceiver(ExpressionSyntax receiver)
        {
            if (receiver is IdentifierNameSyntax style)
                return style.Identifier.ValueText == "Style";
            return LuaLexicalScope.StaticMemberName(receiver) == "Style" &&
                LuaLexicalScope.WithoutParentheses(LuaLexicalScope.ReceiverOf(receiver)) is IdentifierNameSyntax environment &&
                (environment.Identifier.ValueText == "_G" || environment.Identifier.ValueText == "_ENV");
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
                _publishedPhysicalRoots.Add(_physicalRoots[body]);
                var entry = _nodes[body];
                var visibleInputs = entry.ConsumesInputs
                    ? entry.Inputs.Where(input => _nodes[input].Output == ConstructionOutput.Solid && _bindings.TryGetValue(_nodes[input].SolidName, out int visible)
                        && (visible == input || entry.InlineOrdinal > 0 && _nodes[input].SolidName == entry.SolidName)).ToArray()
                    : Array.Empty<int>();
                _additions.Add(new LuaSolidAddition(body, bucket.Offset, model.Identifier.ValueText,
                    statement.Span.Start, statement.Span.Length, visibleInputs, GetInternalComments(statement), add.Expressions[0].Span.Start));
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
                _unresolvedPublication = null;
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
