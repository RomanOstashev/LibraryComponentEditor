using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed class LuaConstructionSync
    {
        private string _parsedText;
        private Dictionary<Guid, LuaConstruction> _constructions = new Dictionary<Guid, LuaConstruction>();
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
            var nodes = new ConstructionNode[entries.Length];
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

                var inputs = entry.Inputs.Select(index => new ConstructionInput(ids[index], entry.ConsumesInputs)).ToArray();
                var source = new LuaSourceRange(entry.Start, entry.Length);
                nodes[i] = new ConstructionNode(id, entry.Name, entry.Output, source, inputs);
            }

            Model = analysis.PublishedSolids == null
                ? new ConstructionModel(nodes)
                : ConstructionModel.FromPublishedSolids(nodes, analysis.PublishedSolids.Select(i => ids[i]));
            _ids = nextIds;
            _constructions = editable;
            _parsedText = text;
            Status = entries.Any(entry => entry.IsFragment) ? "В дереве есть фрагменты Lua." : "";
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
