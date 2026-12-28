using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ConstructionTree
{
    internal enum ConstructionRole
    {
        Auxiliary,
        Operand,
        Result,
        Unpublished
    }

    internal sealed class ConstructionModel
    {
        private readonly Dictionary<Guid, ConstructionNode> _nodesById = new Dictionary<Guid, ConstructionNode>();
        private readonly Dictionary<Guid, List<ConstructionNode>> _dependents;
        private readonly HashSet<Guid> _consumedSolids = new HashSet<Guid>();
        private readonly Dictionary<Guid, Guid> _sceneRoots = new Dictionary<Guid, Guid>();
        private readonly Dictionary<Guid, Guid> _basisTerminals = new Dictionary<Guid, Guid>();

        private readonly HashSet<Guid> _publishedSolids;

        public ConstructionModel(params ConstructionNode[] nodes) : this(nodes, null) { }

        internal static ConstructionModel FromPublishedSolids(ConstructionNode[] nodes, IEnumerable<Guid> publishedSolids)
        {
            return new ConstructionModel(nodes, new HashSet<Guid>(publishedSolids));
        }

        private ConstructionModel(ConstructionNode[] nodes, HashSet<Guid> publishedSolids)
        {
            _publishedSolids = publishedSolids;
            if (nodes == null)
                throw new ArgumentNullException(nameof(nodes));
            var snapshot = (ConstructionNode[])nodes.Clone();

            foreach (var node in snapshot)
            {
                if (node == null)
                    throw new ArgumentException("Построение не задано.", nameof(nodes));
                if (_nodesById.ContainsKey(node.Id))
                    throw new ArgumentException($"Повторяется идентификатор построения «{node.Name}».", nameof(nodes));

                _nodesById.Add(node.Id, node);
            }

            _dependents = snapshot.ToDictionary(node => node.Id, node => new List<ConstructionNode>());
            foreach (var node in snapshot)
            {
                foreach (var input in node.Inputs)
                {
                    if (!_nodesById.TryGetValue(input.NodeId, out var inputNode))
                        throw new ArgumentException($"Не найден вход построения «{node.Name}».", nameof(nodes));

                    if (input.ConsumesSolid)
                    {
                        if (inputNode.Output != ConstructionOutput.Solid || node.Output != ConstructionOutput.Solid)
                            throw new ArgumentException($"Операнд построения «{node.Name}» должен связывать два тела.", nameof(nodes));

                        _consumedSolids.Add(input.NodeId);
                    }

                    _dependents[input.NodeId].Add(node);
                }
            }

            Nodes = Array.AsReadOnly(snapshot);
            EvaluationOrder = GetEvaluationOrder(snapshot, _dependents);
            ResultSolids = Array.AsReadOnly(EvaluationOrder.Where(node => GetRole(node.Id) == ConstructionRole.Result).ToArray());
            // Canonical identity is shared by the tree, scene, and edit previews.
            foreach (var node in EvaluationOrder)
                _sceneRoots.Add(node.Id, LuaPrimitiveSignatures.IsTransform(node.Operation)
                    ? _sceneRoots[node.Inputs[0].NodeId] : node.Id);
            // Preserve declaration order, even when dependencies change evaluation order.
            BasisTerminals = Array.AsReadOnly(Nodes.Where(node => node.Output == ConstructionOutput.Auxiliary &&
                LuaPrimitiveSignatures.IsBasisOperation(node.Operation))
                .GroupBy(node => _sceneRoots[node.Id])
                .Select(group => (Root: group.Key, Terminal: group.Last().Id)).ToArray());
            foreach (var basis in BasisTerminals)
                _basisTerminals.Add(basis.Root, basis.Terminal);
        }

        public IReadOnlyList<ConstructionNode> Nodes { get; }
        public IReadOnlyList<ConstructionNode> EvaluationOrder { get; }
        // Only these nodes contribute bodies to ModelGeometry:AddSolid.
        public IReadOnlyList<ConstructionNode> ResultSolids { get; }

        public ConstructionNode GetNode(Guid id) => _nodesById[id];

        internal static bool IsSolidAction(ConstructionNode node) => LuaPrimitiveSignatures.IsTransform(node.Operation)
            || node.Operation == LuaPrimitiveSignatures.CloneOperation;

        internal ConstructionNode GetActionRoot(ConstructionNode node)
        {
            while (IsSolidAction(node) && !(node.Output == ConstructionOutput.Auxiliary && node.Operation == LuaPrimitiveSignatures.CloneOperation))
                node = GetNode(node.Inputs[0].NodeId);
            return node;
        }

        // A copy is a distinct physical body, even if subsequent transforms are chained.
        internal ConstructionNode GetSceneSelectionRoot(ConstructionNode node) => GetNode(SceneRoot(node.Id));

        internal Guid SceneRoot(Guid id) => _sceneRoots.TryGetValue(id, out var root) ? root : id;

        internal IReadOnlyList<(Guid Root, Guid Terminal)> BasisTerminals { get; }

        internal Guid BasisTerminal(Guid id) => _basisTerminals.TryGetValue(SceneRoot(id), out var terminal) ? terminal : id;

        // Distinct Lua bindings and terminal transformations can still refer to
        // the same mutable STDL solid. A Clone starts a new physical body.
        internal bool AreDistinctPhysicalBodies(IEnumerable<Guid> operands)
        {
            var roots = new HashSet<Guid>();
            foreach (var id in operands)
                if (!_nodesById.TryGetValue(id, out var node) || node.Output != ConstructionOutput.Solid ||
                    !roots.Add(GetSceneSelectionRoot(node).Id))
                    return false;
            return true;
        }

        internal bool HasOtherBooleanVersion(Guid id)
        {
            var root = GetSceneSelectionRoot(GetNode(id)).Id;
            return Nodes.Where(node => LuaPrimitiveSignatures.IsBoolean(node.Operation))
                .SelectMany(node => node.Inputs).Any(input => input.NodeId != id &&
                    GetSceneSelectionRoot(GetNode(input.NodeId)).Id == root);
        }

        internal IEnumerable<ConstructionNode> SceneSelectionChain(ConstructionNode node)
        {
            while (true)
            {
                yield return node;
                if (!LuaPrimitiveSignatures.IsTransform(node.Operation))
                    yield break;
                node = GetNode(node.Inputs[0].NodeId);
            }
        }

        internal IEnumerable<ConstructionNode> GetRemovalOrder(Guid id) => GetRemovalOrder(new[] { id });

        internal IEnumerable<ConstructionNode> GetRemovalOrder(IEnumerable<Guid> ids)
        {
            var affected = new HashSet<Guid>();
            var pending = new Stack<Guid>(ids);
            while (pending.Count != 0)
            {
                var current = pending.Pop();
                if (affected.Add(current))
                    foreach (var dependent in GetDependents(current))
                        pending.Push(dependent.Id);
            }
            return EvaluationOrder.Reverse().Where(node => affected.Contains(node.Id));
        }

        internal IEnumerable<ConstructionNode> GetActions(Guid rootId) => Nodes
            .Where(node => IsSolidAction(node) && node.Id != rootId && GetActionRoot(node).Id == rootId);

        internal IEnumerable<ConstructionNode> GetDependents(Guid id) => _dependents[id].Distinct();

        internal bool HasOtherSolidConsumer(Guid inputId, Guid excludedNodeId) =>
            _dependents[inputId].Any(node => node.Id != excludedNodeId &&
                node.Inputs.Any(input => input.NodeId == inputId && input.ConsumesSolid));

        public ConstructionRole GetRole(Guid id)
        {
            if (GetNode(id).Output == ConstructionOutput.Auxiliary)
                return ConstructionRole.Auxiliary;

            if (_publishedSolids != null && _publishedSolids.Contains(id))
                return ConstructionRole.Result;
            if (_consumedSolids.Contains(id))
                return ConstructionRole.Operand;
            return _publishedSolids == null ? ConstructionRole.Result : ConstructionRole.Unpublished;
        }

        private static IReadOnlyList<ConstructionNode> GetEvaluationOrder(ConstructionNode[] nodes,
            Dictionary<Guid, List<ConstructionNode>> dependents)
        {
            var pending = nodes.ToDictionary(node => node.Id, node => node.Inputs.Count);
            var ready = new Queue<ConstructionNode>(nodes.Where(node => node.Inputs.Count == 0));
            var order = new List<ConstructionNode>(nodes.Length);
            while (ready.Count != 0)
            {
                var node = ready.Dequeue();
                order.Add(node);
                foreach (var dependent in dependents[node.Id])
                {
                    if (--pending[dependent.Id] == 0)
                        ready.Enqueue(dependent);
                }
            }

            if (order.Count != nodes.Length)
                throw new ArgumentException("Зависимости построений содержат цикл.", nameof(nodes));

            return order.AsReadOnly();
        }
    }
}
