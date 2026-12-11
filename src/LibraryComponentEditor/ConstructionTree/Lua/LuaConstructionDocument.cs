using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        private readonly LuaDiagnostics _parser;
        private string _parsedText;
        private LuaConstructionSnapshot _snapshot =
            new LuaConstructionSnapshot(new LuaAnalysis(null, Array.Empty<LuaConstruction>()));

        internal LuaConstructionDocument(LuaDiagnostics parser) => _parser = parser;

        internal ConstructionModel Model => _snapshot.Model;
        internal string Status { get; private set; } = "";

        internal void Refresh(string text, LuaAnalysis analysis)
        {
            if (analysis.Diagnostic == null)
                Accept(text, new LuaConstructionSnapshot(analysis, _snapshot));
            else
            {
                _parsedText = null;
                Status = "Показано последнее корректное дерево. " + analysis.Diagnostic;
            }
        }

        internal void Accept(Change change) => Accept(change.Text, change.Snapshot);

        private void Accept(string text, LuaConstructionSnapshot snapshot)
        {
            _snapshot = snapshot;
            _parsedText = text;
            Status = snapshot.Analysis.Constructions.Any(entry => entry.IsFragment) ? "В дереве есть фрагменты Lua." : "";
        }

        internal bool IsCurrent(string text) => _parsedText != null && text == _parsedText;

        internal IEnumerable<KeyValuePair<Guid, double[]>> ResultBlocks => Model.ResultSolids
            .Select(node => new KeyValuePair<Guid, double[]>(node.Id, GetBlockValues(_snapshot.EntryFor(node.Id))))
            .Where(block => block.Value != null);

        internal double[] GetEditableBlock(string text, Guid id) =>
            IsCurrent(text) ? GetBlockValues(_snapshot.EditableEntryFor(id)) : null;

        internal bool CanRemove(string text, Guid id) => IsCurrent(text) && _snapshot.EditableEntryFor(id) != null;

        internal Guid? FindConstruction(string name) => _snapshot.FindConstruction(name);

        private static bool IsBlock(LuaConstruction entry) => entry?.Operation == "CreateBlock"
            && (entry.Numbers.Length == 3 || entry.Numbers.Length == 6);

        private static double[] GetBlockValues(LuaConstruction entry)
        {
            if (!IsBlock(entry))
                return null;

            var values = new double[6];
            for (int i = 0; i < entry.Numbers.Length; i++)
                values[i] = entry.Numbers[i].Value;
            return values;
        }

        internal sealed class Change
        {
            internal Change(string text, LuaConstructionSnapshot snapshot, string name)
            {
                Text = text;
                Snapshot = snapshot;
                Name = name;
            }

            internal string Text { get; }
            internal LuaConstructionSnapshot Snapshot { get; }
            internal string Name { get; }
        }
    }
}
