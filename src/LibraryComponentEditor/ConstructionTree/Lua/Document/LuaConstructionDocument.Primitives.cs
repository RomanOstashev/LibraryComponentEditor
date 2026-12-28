using System;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        internal Change PrepareEdit(ConstructionEditRequest request, out string error)
        {
            string operation = request.Operation;
            if (operation == LuaPrimitiveSignatures.PlacementOperation)
                return PreparePlacement(request, out error);
            if (LuaPrimitiveSignatures.IsBoolean(operation))
                return request.TargetId.HasValue ? PrepareSubtractionEdit(request, out error) : PrepareBoolean(request, out error);
            if (LuaPrimitiveSignatures.IsTransform(operation) || operation == LuaPrimitiveSignatures.CloneOperation)
                return PrepareDerived(request, out error);

            error = "Для текущего Lua нельзя безопасно применить построение. Проверьте синтаксис и связанные параметры.";
            string text = MakePrimitiveEdit(request, out string name, ref error);
            var snapshot = AnalyzeEditedConstruction(text, name, operation, out int index, ref error,
                "Выражение недоступно в месте использования. Проверьте имена и порядок объявления.");
            if (snapshot == null)
                return null;

            var proposed = snapshot.Values.GetPrimitive(index);
            var analysis = snapshot.Analysis;
            if (!MatchesEditedArguments(analysis, index, request.Values, proposed, request.Bindings, request.Formulas)
                || !MatchesPlacementBinding(request, analysis, index)
                || (!request.TargetId.HasValue && (analysis.PublishedSolids == null || !analysis.PublishedSolids.Contains(index))))
            {
                error = "Построение не удалось связать с Lua. Черновик сохранён.";
                return null;
            }

            return new Change(text, snapshot, name, proposed);
        }

        private string MakePrimitiveEdit(ConstructionEditRequest request, out string name, ref string error)
        {
            string source = request.Source;
            string operation = request.Operation;
            var id = request.TargetId;
            var values = request.Values;
            name = null;
            int dimensions = LuaPrimitiveSignatures.DimensionCount(operation, values.Length);
            bool prism = operation == LuaPrimitiveSignatures.PrismOperation;
            if (!IsCurrent(source) || !LuaPrimitiveSignatures.HasEditablePlacement(operation)
                || !HasValidEditArguments(values, request.Bindings, dimensions + 3)
                || prism && !LuaPrimitiveSignatures.IsPrismDimensionCount(dimensions)
                || request.LiteralOverrides != null && ((!prism && !request.ChangePlacementBinding) || request.LiteralOverrides.Length != values.Length)
                || values.Where((value, i) => LuaPrimitiveSignatures.IsPositiveDimension(operation, i, dimensions)).Any(value => value <= 0))
                return null;

            if (!id.HasValue)
            {
                var publication = _snapshot.Analysis.Publication;
                if (publication == null)
                    return null;
                int ordinal = Model.Nodes.Count(node => node.Operation == operation
                    && node.Source.Start < publication.Offset) + 1;
                var locals = new LuaParameterLocals(_snapshot.Analysis, publication.SolidOffset, 0);
                var references = ResolvePrimitiveExpressions(request.Bindings, request.Formulas, locals, publication.SolidOffset, ref error);
                if (references == null)
                    return null;
                string placementExpression = null;
                if (request.PlacementId.HasValue && !TryPlacementName(request, out placementExpression))
                    return null;
                var text = PrimitiveLuaEdit.Create(source, publication, Model.ResultSolids.Select(node => _snapshot.EntryFor(node.Id).SolidName), _snapshot.Analysis.Identifiers,
                    ordinal, operation, dimensions, values, references, out name, request.ForcePlacement, placementExpression);
                return locals.InsertDeclarations(text);
            }

            var entry = _snapshot.EditableEntryFor(id.Value);
            if (entry?.Operation != operation)
                return null;

            name = entry.Name;
            var before = GetPrimitiveValues(id.Value);
            if (before == null)
                return null;
            var parameterLocals = new LuaParameterLocals(_snapshot.Analysis, entry.Start, entry.ParameterScopeOffset);
            var parameterReferences = ResolvePrimitiveExpressions(request.Bindings, request.Formulas, parameterLocals, entry.Start, ref error);
            if (parameterReferences == null)
                return null;
            string placementOverride = null;
            if (request.ChangePlacementBinding)
            {
                if (!LuaPrimitiveSignatures.SupportsNamedPlacement(operation))
                    return null;
                if (request.PlacementId.HasValue)
                {
                    if (!TryPlacementName(request, out placementOverride))
                        return null;
                }
                else
                    placementOverride = PrimitiveLuaEdit.PlacementExpression(operation, dimensions, values, parameterReferences);
            }
            string candidate;
            if (prism && request.PrismVertexMap != null)
            {
                candidate = PrimitiveLuaEdit.EditPrismVertices(source, entry, dimensions, before, values, parameterReferences,
                    request.PrismVertexMap, request.ForcePlacement, request.LiteralOverrides, placementOverride);
                if (candidate == null)
                    error = "Не удалось безопасно изменить список вершин. Сохраните комментарии и выражения Lua вручную.";
            }
            else if (before.Length != values.Length)
                return null;
            else
                candidate = PrimitiveLuaEdit.Edit(source, entry, dimensions, before, values, parameterReferences, request.ForcePlacement, request.LiteralOverrides, placementOverride);
            if (candidate != null && request.ChangePlacementBinding && request.PlacementId.HasValue)
                candidate = RelocateLatePlacement(request, candidate, entry);
            return candidate == null ? null : parameterLocals.InsertDeclarations(candidate);
        }

        internal bool TryGetNumberEdit(string text, Guid id, int index, double value,
            out LuaSourceRange range, out string replacement)
        {
            range = null;
            replacement = null;
            var entry = _snapshot.EditableEntryFor(id);
            if (!IsCurrent(text) || entry == null || index < 0 || index >= entry.Numbers.Length
                || !NumericValue.IsFinite(value))
                return false;

            var argument = entry.Numbers[index];
            if (!argument.CanEditLiteral || (LuaPrimitiveSignatures.IsPositiveDimension(entry.Operation, index, entry.DimensionCount) && value <= 0))
                return false;

            range = new LuaSourceRange(argument.Start, argument.Length);
            replacement = LuaTextEdits.FormatNumber(value);
            return true;
        }
    }
}
