using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        private readonly LuaDiagnostics _parser;
        private string _parsedText;
        private StyleParameterValues _parameters;
        private LuaConstructionSnapshot _snapshot =
            new LuaConstructionSnapshot(new LuaAnalysis(null, Array.Empty<LuaConstruction>()));

        internal LuaConstructionDocument(LuaDiagnostics parser) => _parser = parser;

        internal StyleParameterValues ParameterValues => _parameters;
        internal ConstructionModel Model => _snapshot.Model;
        internal string Status { get; private set; } = "";

        internal void Refresh(string text, LuaAnalysis analysis)
        {
            var snapshot = analysis.Diagnostic == null ? CreateSnapshot(analysis) : null;
            string error = analysis.Diagnostic ?? snapshot.Values.FormulaDiagnostic;
            if (error == null)
                Accept(text, snapshot);
            else
            {
                _parsedText = null;
                Status = "Показан последний корректный результат. " + error;
            }
        }

        internal void SetParameterValues(StyleParameterValues parameters)
        {
            _parameters = parameters;
            if (_parsedText != null)
                Refresh(_parsedText, _snapshot.Analysis);
        }

        private LuaConstructionSnapshot CreateSnapshot(LuaAnalysis analysis) =>
            new LuaConstructionSnapshot(analysis, _snapshot, _parameters);

        internal void Accept(Change change) => Accept(change.Text, change.Snapshot);

        private void Accept(string text, LuaConstructionSnapshot snapshot)
        {
            _snapshot = snapshot;
            _parsedText = text;
            if (_trialInputs != null)
                _trialValues = new LuaConstructionValues(snapshot.Analysis, _parameters, _trialInputs);
            string fragments = snapshot.Analysis.Constructions.Any(entry => entry.IsFragment) ? "В дереве есть фрагменты Lua." : "";
            Status = string.Join(" ", new[] { snapshot.ValueDiagnostic, fragments }.Where(message => !string.IsNullOrEmpty(message)));
        }

        internal bool IsCurrent(string text) => _parsedText != null && text == _parsedText;

        internal IEnumerable<KeyValuePair<Guid, double[]>> ResultBlocks => Model.ResultSolids
            .Select(node => new KeyValuePair<Guid, double[]>(node.Id,
                IsBlock(_snapshot.EntryFor(node.Id)) ? (_trialValues ?? _snapshot.Values).GetBlock(_snapshot.IndexOf(node.Id)) : null))
            .Where(block => block.Value != null);

        internal (double[] Values, bool[] ReadOnly, bool[] Bindable, StyleParameterOption[] BoundParameters, string[] Formulas) GetEditableBlock(string text, Guid id)
        {
            var entry = IsCurrent(text) ? _snapshot.EditableEntryFor(id) : null;
            var values = IsBlock(entry) ? GetBlockValues(id) : null;
            if (values == null)
                return default;
            var readOnly = new bool[values.Length];
            var bindable = new bool[values.Length];
            var boundParameters = new StyleParameterOption[values.Length];
            var formulas = new string[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                var number = i < entry.Numbers.Length ? entry.Numbers[i] : null;
                readOnly[i] = number != null && !number.CanEditLiteral;
                bindable[i] = number == null || number.Length > 0;
                var reference = number == null ? null : LuaParameterLocals.FindReference(_snapshot.Analysis, number);
                if (reference != null)
                    boundParameters[i] = _parameters?.FindLengthOption(reference.Group.Name, reference.Parameter.Name);
                if (readOnly[i] && bindable[i] && boundParameters[i] == null)
                    formulas[i] = text.Substring(number.Start, number.Length);
            }
            return (values, readOnly, bindable, boundParameters, formulas);
        }

        internal string PrepareParameterReferenceEdit(string text, string group, string parameter, string replacement)
        {
            if (!IsCurrent(text))
                throw new IOException("Перед изменением параметров исправьте ошибки script.lua.");
            return LuaParameterEdit.Apply(text, _snapshot.Analysis, group, parameter, replacement);
        }

        internal bool CanRemove(string text, Guid id) => IsCurrent(text) && _snapshot.EditableEntryFor(id) != null;

        internal Guid? FindConstruction(string name) => _snapshot.FindConstruction(name);

        private static bool IsBlock(LuaConstruction entry) => entry?.Operation == "CreateBlock"
            && (entry.Numbers.Length == 3 || entry.Numbers.Length == 6);

        private double[] GetBlockValues(Guid id) =>
            IsBlock(_snapshot.EntryFor(id)) ? _snapshot.Values.GetBlock(_snapshot.IndexOf(id)) : null;

        internal sealed class Change
        {
            internal Change(string text, LuaConstructionSnapshot snapshot, string name, double[] blockValues = null)
            {
                Text = text;
                Snapshot = snapshot;
                Name = name;
                BlockValues = blockValues;
            }

            internal string Text { get; }
            internal LuaConstructionSnapshot Snapshot { get; }
            internal string Name { get; }
            internal double[] BlockValues { get; }
        }
    }
}
