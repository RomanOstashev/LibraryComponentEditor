using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        private readonly LuaDiagnostics _luaDiagnostics = new LuaDiagnostics();
        private readonly DispatcherTimer _syncTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        private LuaConstructionDocument _luaDocument;

        internal event Action<ConstructionModel, string> ConstructionsChanged;
        internal string LuaText => LuaSource.Text;

        internal string SavedParameterSnapshot => ParametersSource.SavedText;
        internal bool HasUnsavedLua => LuaSource.HasChanges;
        internal StyleParameterValues ParameterValues => _luaDocument?.ParameterValues;
        internal IEnumerable<(Guid Id, SolidRecipe Shape)> ResultBodies =>
            _luaDocument?.ResultBodies ?? Enumerable.Empty<(Guid, SolidRecipe)>();

        internal IEnumerable<(Guid Id, string Name, double[] Values)> TransformPlacementChoices(Guid? target, Guid? input) =>
            _luaDocument?.TransformPlacementChoices(LuaText, target, input) ?? Enumerable.Empty<(Guid, string, double[])>();

        internal IEnumerable<(Guid Id, string Name, double[] Values)> PlacementChoices(Guid? target) =>
            _luaDocument?.PlacementChoices(LuaText, target) ?? Enumerable.Empty<(Guid, string, double[])>();

        internal SolidRecipe GetWorkingBody(Guid id) => _luaDocument?.GetWorkingBody(id);

        internal SolidRecipe GetDisplayedBody(Guid id) => _luaDocument?.GetDisplayedBody(id);

        internal string VisualizationDiagnostic => _luaDocument?.VisualizationDiagnostic;

        internal bool CanBoolean(string operation, IReadOnlyList<Guid> operands, Guid? target = null) =>
            LuaSource.IsEditing && !HasUnsavedLua && !ParametersSource.HasChanges &&
            (target.HasValue ? _luaDocument?.CanEditSubtraction(LuaText, target.Value, operands) == true
                : _luaDocument?.CanBoolean(LuaText, operation, operands) == true);

        internal (ModelingWorkspace.PrimitivePreview Preview, string Error) PreviewBoolean(
            string operation, IReadOnlyList<Guid> operands) =>
            ModelingWorkspace.BooleanPreview.Calculate(operation,
                operands.Select(id => ModelingWorkspace.PrimitivePreview.FromRecipe(GetWorkingBody(id))).ToArray());

        internal Guid[] SubtractionChoices(Guid target) =>
            _luaDocument?.SubtractionChoices(LuaText, target) ?? Array.Empty<Guid>();

        internal double[] GetBasis(Guid id) => _luaDocument?.GetBasis(id);

        internal double[] GetBasisPreview(Guid id) => _luaDocument?.GetBasisPreview(id);

        internal bool IsBasisAction(Guid? id) => _luaDocument?.IsBasisAction(id) == true;

        internal double[] PreviewBasisAction(ConstructionEditRequest request, out double[] arguments, out string error)
        {
            arguments = null;
            error = "Система координат изменилась. Откройте карточку заново.";
            return _luaDocument?.IsCurrent(request.Source) == true && request.Source == LuaText
                ? _luaDocument.GetBasisActionPreview(request, out arguments, out error) : null;
        }

        internal bool CanDerive(Guid id, string operation) =>
            !HasUnsavedLua && _luaDocument?.CanDerive(LuaText, id, operation) == true;

        internal bool CanToggleTangentEdges(Guid id) =>
            !HasUnsavedLua && _luaDocument?.CanToggleTangentEdges(LuaText, id) == true;

        private void RefreshParameterValues()
        {
            string json = ParametersSource.SavedText;
            if (_luaDocument == null || json == null || json == _modelParameters)
                return;

            _modelParameters = json;
            _luaDocument.SetParameterValues(StyleParameterValues.Read(json));
            if (_luaDocument.IsCurrent(LuaText))
                PublishLuaModel();
            else
                SynchronizeLua();
        }

        internal TemplateScriptEdit PrepareParameterReferenceEdit(string group, string parameter, string replacement)
        {
            if (_template == null)
                return null;
            LuaSource.Refresh();
            if (!LuaSource.IsEditing || LuaSource.HasChanges)
                throw new IOException("Перед изменением технического имени или удалением сохраните правки script.lua.");

            string source = LuaText;
            // Reuse the analysis only when it belongs to this exact source.
            SynchronizeLuaIfChanged(source);
            string updated = _luaDocument.PrepareParameterReferenceEdit(source, group, parameter, replacement);
            if (source != updated)
            {
                var diagnostic = _luaDiagnostics.Check(updated);
                if (diagnostic != null)
                    throw new IOException(diagnostic);
            }
            return new TemplateScriptEdit(_template.ScriptPath, source, updated);
        }

        private void ScheduleLuaSync()
        {
            _syncTimer.Stop();
            if (_luaDocument != null)
                _syncTimer.Start();
            ModelingAvailabilityChanged?.Invoke();
        }

        private void SynchronizeLua()
        {
            _syncTimer.Stop();
            if (_luaDocument == null)
                return;

            string source = LuaSource.Text;
            var analysis = LuaSource.IsEditing
                ? _luaDiagnostics.Analyze(source)
                : LuaAnalysis.FromError("Исходник Lua недоступен.");
            ShowLuaAnalysis(source, analysis);
        }

        private void SynchronizeLuaIfChanged(string source)
        {
            if (!_luaDocument.IsCurrent(source) && !_luaDocument.IsVisualizationBlocked(source))
                SynchronizeLua();
        }

        private void ShowLuaAnalysis(string source, LuaAnalysis analysis)
        {
            _luaDocument.Refresh(source, analysis);
            PublishLuaModel();
        }

        private void PublishLuaModel()
        {
            _syncTimer.Stop();
            ConstructionsChanged?.Invoke(_luaDocument.Model, _luaDocument.Status);
        }

        internal EditableConstruction GetEditablePrimitive(Guid id)
        {
            if (_luaDocument == null || !LuaSource.IsEditing)
                return default;
            SynchronizeLuaIfChanged(LuaText);
            return _luaDocument.GetEditablePrimitive(LuaText, id);
        }

        internal bool HasResolvedPrimitive(Guid id) => _luaDocument?.GetEditablePrimitive(LuaText, id).Values != null;

        internal Guid? FindConstruction(string name) => _luaDocument?.FindConstruction(name);

        internal bool TrialActive => _luaDocument?.TrialActive == true;
        internal string TrialRevalidationError => _luaDocument?.TrialRevalidationError;
        internal IEnumerable<StyleParameterOption> TrialOptions =>
            _luaDocument?.TrialOptions ?? Enumerable.Empty<StyleParameterOption>();

        internal bool TrySetTrials(IReadOnlyDictionary<(string Group, string Name), double> values, out string error)
        {
            error = null;
            return _luaDocument != null && _luaDocument.TrySetTrials(values, out error);
        }
    }
}
