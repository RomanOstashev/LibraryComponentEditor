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
        private readonly Func<SolidRecipe, SolidRecipe, bool> _preservesMesh;
        private string _parsedText;
        private string _visualizationSource;
        private StyleParameterValues _parameters;
        private LuaConstructionSnapshot _snapshot =
            new LuaConstructionSnapshot(new LuaAnalysis(null, Array.Empty<LuaConstruction>()));

        internal LuaConstructionDocument(LuaDiagnostics parser, Func<SolidRecipe, SolidRecipe, bool> preservesMesh = null)
        {
            _parser = parser;
            _preservesMesh = preservesMesh;
        }

        internal StyleParameterValues ParameterValues => _parameters;
        internal ConstructionModel Model => _snapshot.Model;
        internal string Status { get; private set; } = "";
        internal string VisualizationDiagnostic { get; private set; }

        internal void Refresh(string text, LuaAnalysis analysis)
        {
            bool sameUnsupportedSource = IsVisualizationBlocked(text);
            VisualizationDiagnostic = analysis.VisualizationDiagnostic;
            _visualizationSource = VisualizationDiagnostic == null ? null : text;
            if (VisualizationDiagnostic != null)
            {
                // A valid Lua script can lie outside the visual editor's supported
                // subset. Keep manual saving and history available, but never offer
                // a stale tree or mesh as an editable model for these source bytes.
                if (!sameUnsupportedSource)
                    Accept(null, CreateSnapshot(new LuaAnalysis(null, Array.Empty<LuaConstruction>())));
                Status = "Предпросмотр недоступен. " + VisualizationDiagnostic;
                return;
            }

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
            RevalidateTrials();
            string fragments = snapshot.Analysis.Constructions.Any(entry => entry.IsFragment) ? "В дереве есть фрагменты Lua." : "";
            Status = string.Join(" ", new[] { snapshot.ValueDiagnostic, fragments }.Where(message => !string.IsNullOrEmpty(message)));
        }

        internal bool IsCurrent(string text) => _parsedText != null && text == _parsedText;

        internal bool IsVisualizationBlocked(string text) =>
            _visualizationSource != null && text == _visualizationSource;

        internal IEnumerable<(Guid Id, SolidRecipe Shape)> ResultBodies
        {
            get
            {
                var values = _trialValues ?? _snapshot.Values;
                foreach (var node in Model.ResultSolids)
                    if (values.GetSolid(_snapshot.IndexOf(node.Id)) is SolidRecipe shape)
                        yield return (node.Id, shape);
            }
        }

        internal SolidRecipe GetWorkingBody(Guid id) => GetBody(id, _snapshot.Values);

        internal SolidRecipe GetDisplayedBody(Guid id) => GetBody(id, _trialValues ?? _snapshot.Values);

        private SolidRecipe GetBody(Guid id, LuaConstructionValues values) => Model.Nodes.Any(node => node.Id == id)
            ? values.GetSolid(_snapshot.IndexOf(id)) : null;

        internal EditableConstruction GetEditablePrimitive(string text, Guid id)
        {
            var entry = IsCurrent(text) ? _snapshot.EditableEntryFor(id) : null;
            if (entry?.Operation == LuaPrimitiveSignatures.TangentEdgesOperation)
                return default; // Boolean flag is changed by the dedicated command, not the numerical card.
            bool transform = LuaPrimitiveSignatures.IsTransform(entry?.Operation);
            bool placement = entry?.Operation == LuaPrimitiveSignatures.PlacementOperation;
            var values = transform ? _snapshot.Values.GetTransform(_snapshot.IndexOf(id))
                : placement ? _snapshot.Values.GetPlacement(_snapshot.IndexOf(id))
                : IsEditablePrimitive(entry) ? GetPrimitiveValues(id) : null;
            if (values == null)
                return default;
            var readOnly = new bool[values.Length];
            var bindable = new bool[values.Length];
            var boundParameters = new StyleParameterOption[values.Length];
            var formulas = new string[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                var number = i < entry.Numbers.Length ? entry.Numbers[i] : null;
                bool sharedOrigin = entry.PlacementReference >= 0 && i >= entry.DimensionCount;
                readOnly[i] = sharedOrigin || number != null && !number.CanEditLiteral;
                bool rotationExpression = LuaPrimitiveSignatures.IsRotationExpression(entry.Operation, i);
                bindable[i] = (rotationExpression || entry.Operation != LuaPrimitiveSignatures.RotateOperation) && !sharedOrigin && (number == null || number.Length > 0);
                var reference = number == null ? null : LuaParameterLocals.FindReference(_snapshot.Analysis, number);
                if (reference != null)
                    boundParameters[i] = _parameters?.FindOption(reference.Group.Name, reference.Parameter.Name, rotationExpression);
                if (readOnly[i] && bindable[i] && boundParameters[i] == null)
                    formulas[i] = DisplayFormula(text, number, rotationExpression);
            }
            return new EditableConstruction(values, readOnly, bindable, boundParameters, formulas, entry.Operation,
                transform ? (Guid?)Model.Nodes[entry.Inputs[0]].Id : null,
                entry.PlacementReference >= 0 ? (Guid?)Model.Nodes[entry.PlacementReference].Id : null);
        }

        internal string PrepareParameterReferenceEdit(string text, string group, string parameter, string replacement)
        {
            if (!IsCurrent(text))
                throw new IOException("Перед изменением параметров исправьте ошибки script.lua.");
            return LuaParameterEdit.Apply(text, _snapshot.Analysis, group, parameter, replacement);
        }

        internal bool CanRemove(string text, Guid id) => IsCurrent(text) && _snapshot.EditableEntryFor(id) != null;

        internal Guid? FindConstruction(string name) => _snapshot.FindConstruction(name);

        private static bool IsEditablePrimitive(LuaConstruction entry) => LuaPrimitiveSignatures.HasEditablePlacement(entry?.Operation);

        private double[] GetPrimitiveValues(Guid id) =>
            IsEditablePrimitive(_snapshot.EntryFor(id)) ? _snapshot.Values.GetPrimitive(_snapshot.IndexOf(id)) : null;

        internal sealed class Change
        {
            internal Change(string text, LuaConstructionSnapshot snapshot, string name, double[] blockValues = null)
            {
                Text = text;
                Snapshot = snapshot;
                Name = name;
                PrimitiveValues = blockValues;
            }

            internal string Text { get; }
            internal LuaConstructionSnapshot Snapshot { get; }
            internal string Name { get; }
            internal double[] PrimitiveValues { get; }
        }
    }
}
