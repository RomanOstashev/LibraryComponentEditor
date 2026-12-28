using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        internal Change PrepareRemoval(string source, Guid id, out string error)
        {
            string text = MakeRemoval(source, id, out error);
            if (text == null)
                return null;

            error = "Удаление изменит связанные построения. Проверьте Lua и публикацию геометрии.";
            var analysis = _parser.Analyze(text);
            if (analysis.ModelingDiagnostic != null)
                return null;

            var candidate = CreateSnapshot(analysis);
            return MatchesRemoval(id, candidate) ? new Change(text, candidate, Model.GetNode(id).Name) : null;
        }

        internal Change PrepareCascadeRemoval(string source, Guid id, out string error)
        {
            error = "Выберите распознанное построение в актуальном дереве.";
            if (!CanRemove(source, id))
                return null;

            return PrepareBatchRemoval(source, new[] { id }, Array.Empty<string>(), out error);
        }

        internal Change PrepareBatchRemoval(string source, Guid[] ids, string[] ports, out string error)
        {
            error = "Выберите распознанные построения в актуальном дереве.";
            if (ids.Length + ports.Length == 0 || !IsCurrent(source) ||
                ids.Any(id => !CanRemove(source, id)) || ports.Any(port => !CanRemovePortPlacement(source, port)))
                return null;

            // Work on an isolated document: neither source nor original snapshot changes
            // until every selected item and dependent has been removed safely.
            var order = Model.GetRemovalOrder(ids).ToArray();
            var working = new LuaConstructionDocument(_parser)
            {
                _parameters = _parameters,
                _parsedText = source,
                _snapshot = _snapshot
            };
            foreach (string port in ports.Distinct())
            {
                var change = working.PreparePortRemoval(working._parsedText, port, out error);
                if (change == null)
                    return null;
                // Port edits may use an intermediate snapshot to remove pipe parameters.
                // Reconcile it with this document so outstanding construction IDs survive.
                working.Accept(change.Text, working.CreateSnapshot(change.Snapshot.Analysis));
            }
            foreach (var node in order)
            {
                var change = working.PrepareRemoval(working._parsedText, node.Id, out error);
                if (change == null)
                    return null;
                working.Accept(change);
            }
            return new Change(working._parsedText, working._snapshot,
                ids.Length != 0 ? Model.GetNode(ids[0]).Name : ports[0]);
        }

        private string MakeRemoval(string text, Guid id, out string error)
        {
            error = "Выберите распознанное построение в актуальном дереве.";
            if (!CanRemove(text, id))
                return null;

            var entry = _snapshot.EntryFor(id);
            var dependents = Model.GetDependents(id).Select(node => $"«{node.Name}»").ToArray();
            if (dependents.Length != 0)
            {
                error = $"Построение «{entry.Name}» используется в построениях {string.Join(", ", dependents)}.";
                return null;
            }
            int index = _snapshot.IndexOf(id);
            if (_snapshot.Analysis.OtherReferences.Contains(index))
            {
                error = $"Построение «{entry.Name}» используется во фрагменте Lua.";
                return null;
            }

            error = "Исходные тела операции недоступны в месте публикации геометрии.";
            var released = ReleasedInputs(id).Select(input => _snapshot.IndexOf(input)).ToArray();
            return ConstructionLuaRemoval.Apply(text, entry, index, released, _snapshot.Analysis);
        }

        private bool MatchesRemoval(Guid id, LuaConstructionSnapshot proposed)
        {
            if (!Model.Nodes.Where(node => node.Id != id)
                .Select(node => (node.Name, node.Operation))
                .SequenceEqual(proposed.Analysis.Constructions.Select(node => (node.Name, node.Operation))))
                return false;

            var expected = Model.ResultSolids.Where(node => node.Id != id).Select(node => node.Id);
            if (Model.GetRole(id) == ConstructionRole.Result)
            {
                // AddSolid references the same binding before and after a
                // standalone call is deleted, even when its previous version
                // is also used by an earlier Boolean.
                var entry = _snapshot.EntryFor(id);
                expected = expected.Union(entry.IsStandaloneMutation
                    ? new[] { Model.GetNode(id).Inputs[0].NodeId } : ReleasedInputs(id));
            }
            return MatchesPublishedResults(proposed, expected.Select(Model.GetNode).Select(node => node.Name));
        }

        private IEnumerable<Guid> ReleasedInputs(Guid id) => Model.GetNode(id).Inputs
            .Where(input => input.ConsumesSolid && !Model.HasOtherSolidConsumer(input.NodeId, id))
            .Select(input => input.NodeId);
    }
}
