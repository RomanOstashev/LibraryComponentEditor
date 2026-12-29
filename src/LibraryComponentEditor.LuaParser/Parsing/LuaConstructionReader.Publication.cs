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
        private readonly Dictionary<IVariable, (int Offset, List<int> Solids)> _geometry =
            new Dictionary<IVariable, (int, List<int>)>();
        // An actual geometry binding can survive an opaque effect even when
        // its bucket contents cannot. A same-named local in a nested scope is
        // a different variable, not a reference to this ModelGeometry.
        private readonly HashSet<IVariable> _knownGeometryBindings = new HashSet<IVariable>();
        private string _unresolvedPublication;
        private int[] _publishedSolids;
        private int _publicationOffset;
        private int _geometryOffset;
        private int _publicationCount;
        private string _publicationName;
        private readonly Dictionary<int, int[]> _placementsAtGeometry = new Dictionary<int, int[]>();
        private int[] _placementsAtPublication;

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
                bool interleaved = _nodes.Any(node => (node.Output == ConstructionOutput.Solid || node.IsBasis)
                    && node.Start >= _geometryOffset && node.Start < publishAt);
                int declareAt = _publicationName == null || interleaved ? publishAt : _geometryOffset;
                int[] placements = _publicationName == null ? VisiblePlacementBindings()
                    : interleaved ? _placementsAtPublication : _placementsAtGeometry[_geometryOffset];
                return new LuaPublication(publishAt, declareAt, _publicationName, availableSolids, _geometryOffset,
                    _locals.Concat(_shadowedStdlGlobals).Distinct(StringComparer.Ordinal).ToArray(), placements);
            }
            return null;
        }

        private bool BindGeometry(IdentifierNameSyntax name, int offset)
        {
            var binding = _scope.Value.FindVariable(name);
            if (binding == null)
                return false;
            _placementsAtGeometry[offset] = VisiblePlacementBindings();
            Bind(name.Identifier.ValueText);
            _geometry[binding] = (offset, new List<int>());
            _knownGeometryBindings.Add(binding);
            return true;
        }

        private void ForgetGeometryBinding(SyntaxNode name)
        {
            var binding = _scope.Value.FindVariable(name);
            if (binding == null)
                return;
            _geometry.Remove(binding);
            _knownGeometryBindings.Remove(binding);
        }

        private bool TryGetGeometry(IdentifierNameSyntax name, out (int Offset, List<int> Solids) bucket)
        {
            var binding = _scope.Value.FindVariable(name);
            bucket = default;
            return binding != null && _geometry.TryGetValue(binding, out bucket);
        }

        // A later recognized independent publication replaces an earlier unknown
        // geometry. Do not infer publication from unrelated functions.
        private void NoteUnresolvedGeometryCall(ExpressionSyntax receiver, string member)
        {
            receiver = LuaLexicalScope.WithoutParentheses(receiver);
            if (member == "AddSolid" && receiver is IdentifierNameSyntax model &&
                _knownGeometryBindings.Contains(_scope.Value.FindVariable(model)))
                _unresolvedPublication = $"Не удалось распознать AddSolid для геометрии «{model.Identifier.ValueText}». Состав опубликованных тел неизвестен.";
            else if (member == "AddSolid" && receiver is FunctionCallExpressionSyntax constructorCall &&
                constructorCall.Expression is IdentifierNameSyntax constructorName && _scope.Value.IsGlobalBinding(constructorName) &&
                TryReadSimpleCall(receiver, out string constructor, out var args) && constructor == "ModelGeometry" && args.Expressions.Count == 0)
                _unresolvedPublication = "Не удалось распознать AddSolid для ModelGeometry. Состав опубликованных тел неизвестен.";
            else if (member == "SetDetailedGeometry" && IsStyleReceiver(receiver))
                _unresolvedPublication = "Не удалось распознать состав геометрии в Style.SetDetailedGeometry. Состав опубликованных тел неизвестен.";
        }

        private bool IsStyleReceiver(ExpressionSyntax receiver)
        {
            if (receiver is IdentifierNameSyntax style)
                return style.Identifier.ValueText == "Style" && _scope.Value.IsGlobalBinding(style);
            return LuaLexicalScope.StaticMemberName(receiver) == "Style" &&
                IsGlobalEnvironmentReceiver(LuaLexicalScope.ReceiverOf(receiver));
        }

        private bool TryReadGeometryStatement(StatementSyntax statement)
        {
            if (!(statement is ExpressionStatementSyntax command))
                return false;
            if (command.Expression is MethodCallExpressionSyntax method && method.Expression is IdentifierNameSyntax model
                && TryGetGeometry(model, out var bucket) && method.Identifier.ValueText == "AddSolid"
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
                    statement.Span.Start, statement.Span.Length, visibleInputs, GetInternalComments(statement), add.Expressions[0].Span.Start, VisiblePlacementBindings()));
                _additionArguments.Add(add.Expressions[0].Span.Start);
                return true;
            }

            if (command.Expression is FunctionCallExpressionSyntax call
                && call.Expression is MemberAccessExpressionSyntax access && access.MemberName.ValueText == "SetDetailedGeometry"
                && access.Expression is IdentifierNameSyntax style && style.Identifier.ValueText == "Style" && _scope.Value.IsGlobalBinding(style) && !_locals.Contains("Style")
                && call.Argument is ExpressionListFunctionArgumentSyntax args && args.Expressions.Count == 1
                && args.Expressions[0] is IdentifierNameSyntax argument
                && TryGetGeometry(argument, out var published))
            {
                if (IsShadowedStdlGlobal("Style") || IsShadowedStdlGlobal("Style.SetDetailedGeometry"))
                {
                    _unresolvedPublication = "Вызов Style.SetDetailedGeometry может ссылаться на переопределённую функцию Lua.";
                    return false;
                }
                _publicationCount++;
                _unresolvedPublication = null;
                _publishedSolids = published.Solids.Distinct().ToArray();
                _geometryOffset = published.Offset;
                _publicationName = argument.Identifier.ValueText;
                _publicationOffset = statement.Span.Start;
                _placementsAtPublication = VisiblePlacementBindings();
                return true;
            }

            return false;
        }
    }
}
