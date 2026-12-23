using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        // The parser records exact scope and token ranges at the subtraction declaration.
        // Never offer a body declared/rebound later (including a result that depends on this subtraction).
        internal Guid[] SubtractionChoices(string source, Guid target)
        {
            var entry = IsCurrent(source) ? _snapshot.EditableEntryFor(target) : null;
            if (entry?.Operation != LuaPrimitiveSignatures.SubtractOperation || entry.VisibleBodies == null ||
                entry.OperandOffsets?.Length != 2 || entry.OperandLengths?.Length != 2 || _snapshot.Analysis.Publication == null)
                return Array.Empty<Guid>();

            return entry.VisibleBodies.OrderBy(index => index).Select(index => Model.Nodes[index])
                .Where(node => _snapshot.EditableEntryFor(node.Id) != null &&
                    _snapshot.Values.GetSolid(_snapshot.IndexOf(node.Id)) != null &&
                    _snapshot.Analysis.Publication.AvailableSolids.Contains(node.LuaName) &&
                    !Model.Nodes.Any(later => later.Id != node.Id && later.LuaName == node.LuaName &&
                        later.Source.Start >= node.Source.Start + node.Source.Length))
                .Select(node => node.Id).ToArray();
        }

        internal bool CanEditSubtraction(string source, Guid target, IReadOnlyList<Guid> operands)
        {
            if (TrialActive || operands == null || operands.Count != 2 || operands[0] == operands[1])
                return false;
            var choices = new HashSet<Guid>(SubtractionChoices(source, target));
            return operands.All(choices.Contains);
        }

        private Change PrepareSubtractionEdit(ConstructionEditRequest request, out string error)
        {
            error = "Не удалось безопасно заменить операнды. Проверьте порядок объявления и публикацию тел.";
            if (request.Operation != LuaPrimitiveSignatures.SubtractOperation || !request.TargetId.HasValue ||
                !CanEditSubtraction(request.Source, request.TargetId.Value, request.Operands))
                return null;

            Guid target = request.TargetId.Value;
            var entry = _snapshot.EntryFor(target);
            var prior = Model.GetNode(target).Inputs.Select(input => input.NodeId).ToArray();
            var next = request.Operands.ToArray();
            var names = next.Select(id => _snapshot.EntryFor(id).SolidName).ToArray();
            if (prior.SequenceEqual(next) || names.Distinct(StringComparer.Ordinal).Count() != 2)
                return null;

            var analysis = _snapshot.Analysis;
            var publication = analysis.Publication;
            // Keep the result declaration, name, comments, and downstream references intact.
            var edits = next.Select((id, i) => (entry.OperandOffsets[i], entry.OperandLengths[i], names[i])).ToList();
            var released = prior.Except(next).Where(id => !Model.HasOtherSolidConsumer(id, target)
                && Model.GetRole(id) != ConstructionRole.Result).ToArray();
            var consumed = new HashSet<Guid>(next.Except(prior));
            var additions = analysis.Additions.Where(add => add.GeometryOffset == publication.GeometryOffset
                && add.Start < publication.Offset && consumed.Contains(Model.Nodes[add.Body].Id)).ToArray();
            edits.AddRange(additions.Select(add => ConstructionLuaRemoval.ReplaceStatement(request.Source, add.Start, add.Length,
                add.Comments, Array.Empty<string>(), LuaTextEdits.NewlineFor(request.Source))));
            // Released inputs still used in another operation stay consumed; otherwise publish them once.
            string updated = request.Source;
            if (released.Length != 0)
            {
                if (publication.GeometryName == null || released.Any(id =>
                    !publication.AvailableSolids.Contains(_snapshot.EntryFor(id).SolidName)))
                    return null;
                updated = LuaTextEdits.InsertLines(updated, publication.Offset,
                    released.Select(id => LuaTextEdits.AddSolid(publication.GeometryName, _snapshot.EntryFor(id).SolidName)));
            }
            updated = LuaTextEdits.Apply(updated, edits);

            var snapshot = AnalyzeEditedConstruction(updated, entry.Name, entry.Operation, out int index, ref error);
            if (snapshot == null || snapshot.Values.GetSolid(index) == null)
                return null;
            var candidate = snapshot.Model;
            if (snapshot.FindConstruction(entry.Name) != target ||
                !candidate.GetNode(target).Inputs.Select(input => input.NodeId).SequenceEqual(next))
                return null;
            if (!Model.Nodes.Select(node => (node.Name, node.Operation)).SequenceEqual(candidate.Nodes.Select(node => (node.Name, node.Operation))))
                return null;
            var expected = new HashSet<Guid>(Model.ResultSolids.Select(node => node.Id).Where(id => !consumed.Contains(id)).Union(released));
            if (!expected.SetEquals(candidate.ResultSolids.Select(node => node.Id)))
                return null;
            // Verify every recognized dependent still references the same constructions.
            if (Model.Nodes.Where(node => node.Id != target && node.Operation != null && _snapshot.EditableEntryFor(node.Id) != null).Any(node =>
                !candidate.GetNode(node.Id).Inputs.Select(input => input.NodeId).SequenceEqual(node.Inputs.Select(input => input.NodeId))))
                return null;
            return new Change(updated, snapshot, entry.Name, Array.Empty<double>());
        }
    }
}
