using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed class LuaConstructionSync
    {
        private string _parsedText;
        private LuaPublication _publication;
        private LuaAnalysis _analysis;
        private Dictionary<Guid, double[]> _blocks = new Dictionary<Guid, double[]>();
        private Dictionary<Guid, LuaConstruction> _constructions = new Dictionary<Guid, LuaConstruction>();
        private Dictionary<Guid, int> _indexes = new Dictionary<Guid, int>();
        private Dictionary<(string Name, string Operation), Guid> _ids = new Dictionary<(string, string), Guid>();

        internal ConstructionModel Model { get; private set; } = new ConstructionModel();
        internal string Status { get; private set; } = "";

        internal void Refresh(string text, LuaAnalysis analysis)
        {
            if (analysis.Diagnostic != null)
            {
                _parsedText = null;
                Status = "Показано последнее корректное дерево. " + analysis.Diagnostic;
                return;
            }

            var entries = analysis.Constructions;
            var repeatedNames = new HashSet<string>(entries.GroupBy(entry => entry.Name).Where(group => group.Count() > 1)
                .Select(group => group.Key), StringComparer.Ordinal);
            var ids = new Guid[entries.Length];
            var nextIds = new Dictionary<(string, string), Guid>();
            var editable = new Dictionary<Guid, LuaConstruction>();
            var indexes = new Dictionary<Guid, int>();
            var nodes = new ConstructionNode[entries.Length];
            var blocks = new Dictionary<Guid, double[]>();
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                Guid id = Guid.NewGuid();
                if (!entry.IsFragment && !repeatedNames.Contains(entry.Name))
                {
                    var key = (entry.Name, entry.Operation);
                    if (_ids.TryGetValue(key, out Guid previous))
                        id = previous;
                    nextIds.Add(key, id);
                    editable.Add(id, entry);
                }
                ids[i] = id;
                indexes.Add(id, i);
                if (GetBlockValues(entry) is double[] values)
                    blocks.Add(id, values);

                var inputs = entry.Inputs.Select(index => new ConstructionInput(ids[index], entry.ConsumesInputs)).ToArray();
                var source = new LuaSourceRange(entry.Start, entry.Length);
                nodes[i] = new ConstructionNode(id, entry.Name, entry.Operation, entry.Output, source, inputs);
            }

            Model = analysis.PublishedSolids == null
                ? new ConstructionModel(nodes)
                : ConstructionModel.FromPublishedSolids(nodes, analysis.PublishedSolids.Select(i => ids[i]));
            _blocks = blocks;
            _publication = analysis.Publication;
            _ids = nextIds;
            _constructions = editable;
            _indexes = indexes;
            _analysis = analysis;
            _parsedText = text;
            Status = entries.Any(entry => entry.IsFragment) ? "В дереве есть фрагменты Lua." : "";
        }

        internal bool IsCurrent(string text) => _parsedText != null && text == _parsedText;

        internal IEnumerable<KeyValuePair<Guid, double[]>> ResultBlocks => Model.ResultSolids
            .Where(node => _blocks.ContainsKey(node.Id))
            .Select(node => new KeyValuePair<Guid, double[]>(node.Id, _blocks[node.Id]));

        internal double[] GetEditableBlock(string text, Guid id)
        {
            return IsCurrent(text) && _constructions.TryGetValue(id, out var entry)
                ? GetBlockValues(entry) : null;
        }

        internal bool CanRemove(string text, Guid id) => IsCurrent(text) && _constructions.ContainsKey(id);

        internal string MakeRemoval(string text, Guid id, out string error)
        {
            error = "Выберите распознанное построение в актуальном дереве.";
            if (!CanRemove(text, id))
                return null;

            var entry = _constructions[id];
            var dependents = Model.Nodes.Where(node => node.Inputs.Any(input => input.NodeId == id))
                .Select(node => $"«{node.Name}»").ToArray();
            if (dependents.Length != 0)
            {
                error = $"Построение «{entry.Name}» используется в построениях {string.Join(", ", dependents)}.";
                return null;
            }
            int index = _indexes[id];
            if (_analysis.OtherReferences.Contains(index))
            {
                error = $"Построение «{entry.Name}» используется во фрагменте Lua.";
                return null;
            }

            error = "Исходные тела операции недоступны в месте публикации геометрии.";
            var released = ReleasedInputs(id).Select(input => _indexes[input]).ToArray();
            return ConstructionLuaRemoval.Apply(text, entry, index, released, _analysis);
        }

        internal bool MatchesRemoval(Guid id, LuaAnalysis candidate)
        {
            if (candidate.Diagnostic != null || !Model.Nodes.Where(node => node.Id != id)
                .Select(node => (node.Name, node.Operation))
                .SequenceEqual(candidate.Constructions.Select(node => (node.Name, node.Operation))))
                return false;

            var expected = Model.ResultSolids.Where(node => node.Id != id).Select(node => node.Id);
            if (Model.GetRole(id) == ConstructionRole.Result)
                expected = expected.Union(ReleasedInputs(id));
            var proposed = new LuaConstructionSync();
            proposed.Refresh("", candidate);
            return expected.Select(Model.GetNode).Select(node => node.Name).OrderBy(name => name, StringComparer.Ordinal)
                .SequenceEqual(proposed.Model.ResultSolids.Select(node => node.Name).OrderBy(name => name, StringComparer.Ordinal));
        }

        private IEnumerable<Guid> ReleasedInputs(Guid id)
        {
            var stillConsumed = new HashSet<Guid>(Model.Nodes.Where(node => node.Id != id)
                .SelectMany(node => node.Inputs).Where(input => input.ConsumesSolid).Select(input => input.NodeId));
            return Model.GetNode(id).Inputs.Where(input => input.ConsumesSolid && !stillConsumed.Contains(input.NodeId))
                .Select(input => input.NodeId);
        }

        internal string MakeBlockEdit(string source, Guid? id, double[] values, out string name)
        {
            name = null;
            if (!IsCurrent(source) || values.Length != 6 || values.Any(value => double.IsNaN(value) || double.IsInfinity(value))
                || values.Take(3).Any(value => value <= 0))
                return null;

            if (!id.HasValue)
            {
                if (_publication == null)
                    return null;
                int ordinal = Model.Nodes.Count(node => _blocks.ContainsKey(node.Id)
                    && node.Source.Start < _publication.Offset) + 1;
                return BlockLuaEdit.Create(source, _publication, Model.ResultSolids, ordinal, values, out name);
            }

            if (!_constructions.TryGetValue(id.Value, out var entry) || entry.Operation != "CreateBlock")
                return null;

            name = entry.Name;
            return BlockLuaEdit.Edit(source, entry, values);
        }

        internal static double[] GetBlockValues(LuaConstruction entry)
        {
            if (entry.Operation != "CreateBlock" || (entry.Numbers.Length != 3 && entry.Numbers.Length != 6))
                return null;

            var values = new double[6];
            for (int i = 0; i < entry.Numbers.Length; i++)
                values[i] = entry.Numbers[i].Value;
            return values;
        }

        internal bool TryGetNumberEdit(string text, Guid id, int index, double value,
            out LuaSourceRange range, out string replacement)
        {
            range = null;
            replacement = null;
            if (_parsedText == null || !string.Equals(text, _parsedText, StringComparison.Ordinal)
                || !_constructions.TryGetValue(id, out var entry) || index < 0 || index >= entry.Numbers.Length
                || double.IsNaN(value) || double.IsInfinity(value))
                return false;

            var argument = entry.Numbers[index];
            if (argument.Length == 0 || (entry.Output == ConstructionOutput.Solid && value <= 0))
                return false;

            range = new LuaSourceRange(argument.Start, argument.Length);
            replacement = value.ToString("R", CultureInfo.InvariantCulture);
            return true;
        }
    }
}
