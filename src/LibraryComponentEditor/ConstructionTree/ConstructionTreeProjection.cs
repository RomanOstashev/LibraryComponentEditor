using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ConstructionTree
{
    // One canonical tree branch per physical body. Transformations stay with that body;
    // copies are separate branches. A consumed branch belongs to its first Boolean consumer.
    // Other references remain links so shared operands never expand the DAG into duplicate trees.
    internal sealed class ConstructionTreeProjection
    {
        private readonly ConstructionModel _model;
        private readonly Dictionary<Guid, Guid> _bodyRoots = new Dictionary<Guid, Guid>();
        private readonly Dictionary<Guid, (Guid Consumer, int Index)> _owners =
            new Dictionary<Guid, (Guid, int)>();

        internal ConstructionTreeProjection(ConstructionModel model)
        {
            _model = model;
            foreach (var node in model.EvaluationOrder)
                _bodyRoots.Add(node.Id, LuaPrimitiveSignatures.IsTransform(node.Operation)
                    ? _bodyRoots[node.Inputs[0].NodeId] : node.Id);

            var published = new HashSet<Guid>(model.ResultSolids.Select(node => _bodyRoots[node.Id]));
            foreach (var node in model.Nodes.Where(node => LuaPrimitiveSignatures.IsBoolean(node.Operation)))
                for (int i = 0; i < node.Inputs.Count; i++)
                {
                    var root = _bodyRoots[node.Inputs[i].NodeId];
                    if (!published.Contains(root) && !_owners.ContainsKey(root))
                        _owners.Add(root, (node.Id, i));
                }
        }

        internal IEnumerable<ConstructionNode> Roots => _model.Nodes.Where(node =>
            node.DeclaredParameter == null && (ConstructionModel.IsSolidAction(node)
                ? IsDetachedCopy(node)
                : !_owners.ContainsKey(node.Id)));

        internal IEnumerable<ConstructionNode> Actions(ConstructionNode node) =>
            _model.GetDependents(node.Id).Where(action => ConstructionModel.IsSolidAction(action)
                && action.Inputs[0].NodeId == node.Id
                && (_bodyRoots[action.Id] == _bodyRoots[node.Id]
                    || !_owners.ContainsKey(action.Id) && !IsDetachedCopy(action)));

        // A surviving copy of a consumed body remains an independent tree root, so
        // hiding the Boolean result does not accidentally hide that unrelated result.
        internal bool IsDetachedCopy(ConstructionNode node) =>
            node.Operation == LuaPrimitiveSignatures.CloneOperation
            && (node.Output == ConstructionOutput.Auxiliary ||
                !_owners.ContainsKey(node.Id) && _owners.ContainsKey(_bodyRoots[node.Inputs[0].NodeId]));

        internal bool OwnsOperand(ConstructionNode consumer, int index, out ConstructionNode root)
        {
            var id = _bodyRoots[consumer.Inputs[index].NodeId];
            root = _model.GetNode(id);
            return _owners.TryGetValue(id, out var owner) && owner.Consumer == consumer.Id && owner.Index == index;
        }

        internal bool HasDetachedSource(ConstructionNode node) =>
            node.Operation == LuaPrimitiveSignatures.CloneOperation &&
            (_owners.ContainsKey(node.Id) || IsDetachedCopy(node));
    }
}
