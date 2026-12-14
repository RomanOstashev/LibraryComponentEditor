using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    // One index ties the parser's source positions to the IDs used by the tree and the scene.
    internal sealed class LuaConstructionSnapshot
    {
        private readonly Dictionary<Guid, int> _indexes = new Dictionary<Guid, int>();
        private readonly Dictionary<string, (string Operation, Guid Id)> _editable =
            new Dictionary<string, (string, Guid)>(StringComparer.Ordinal);

        internal LuaConstructionSnapshot(LuaAnalysis analysis, LuaConstructionSnapshot previous = null,
            StyleParameterValues parameters = null)
        {
            Analysis = analysis;
            Values = new LuaConstructionValues(analysis, parameters);
            ValueDiagnostic = Values.Diagnostic ?? Enumerable.Range(0, analysis.Constructions.Length)
                .Select(Values.CheckBlock).FirstOrDefault(message => message != null);
            var entries = analysis.Constructions;
            var repeatedNames = new HashSet<string>(entries.GroupBy(entry => entry.Name)
                .Where(group => group.Count() > 1).Select(group => group.Key), StringComparer.Ordinal);
            var ids = new Guid[entries.Length];
            var nodes = new ConstructionNode[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                bool editable = !entry.IsFragment && !repeatedNames.Contains(entry.Name);
                Guid id = (editable ? previous?.FindEditable(entry) : null) ?? Guid.NewGuid();
                if (editable)
                    _editable.Add(entry.Name, (entry.Operation, id));

                ids[i] = id;
                _indexes.Add(id, i);
                var inputs = entry.Inputs.Select(index => new ConstructionInput(ids[index], entry.ConsumesInputs)).ToArray();
                nodes[i] = new ConstructionNode(id, entry.Name, entry.Operation, entry.Output,
                    new LuaSourceRange(entry.Start, entry.Length), inputs);
            }

            Model = analysis.PublishedSolids == null
                ? new ConstructionModel(nodes)
                : ConstructionModel.FromPublishedSolids(nodes, analysis.PublishedSolids.Select(index => ids[index]));
        }

        internal LuaAnalysis Analysis { get; }
        internal LuaConstructionValues Values { get; }
        internal string ValueDiagnostic { get; }
        internal ConstructionModel Model { get; }
        internal int IndexOf(Guid id) => _indexes[id];
        internal LuaConstruction EntryFor(Guid id) => Analysis.Constructions[IndexOf(id)];

        internal LuaConstruction EditableEntryFor(Guid id)
        {
            if (!_indexes.TryGetValue(id, out int index))
                return null;
            var entry = Analysis.Constructions[index];
            return FindEditable(entry) == id ? entry : null;
        }

        internal Guid? FindConstruction(string name) =>
            Model.Nodes.FirstOrDefault(node => node.Name == name)?.Id;

        private Guid? FindEditable(LuaConstruction entry) =>
            _editable.TryGetValue(entry.Name, out var match) && match.Operation == entry.Operation
                ? match.Id : (Guid?)null;
    }
}
