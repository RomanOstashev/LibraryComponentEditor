using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using LibraryComponentEditor.ConstructionTree;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        // Presentation state only. It is not part of Lua, JSON, or template undo history.
        private readonly HashSet<(Guid? Body, string Port)> _hiddenObjects = new HashSet<(Guid?, string)>();
        private readonly HashSet<(Guid? Body, string Port)> _availableObjects = new HashSet<(Guid?, string)>();
        private readonly Dictionary<ConstructionRow, HashSet<(Guid? Body, string Port)>> _visibilityScopes =
            new Dictionary<ConstructionRow, HashSet<(Guid?, string)>>();

        private bool IsBodyVisible(Guid id) => !_hiddenObjects.Contains((id, null));
        private bool IsPortVisible(string name) => !_hiddenObjects.Contains((null, name));

        private void InitializeSceneVisibility()
        {
            Constructions.VisibilityRequested += ToggleVisibility;
            Scene.VisibilityAvailability = ContextVisibilityAvailability;
            Scene.VisibilityRequested += ChangeContextVisibility;
        }

        private void ResetSceneVisibility()
        {
            _hiddenObjects.Clear();
            _availableObjects.Clear();
            _visibilityScopes.Clear();
        }

        private void RefreshVisibilityRows()
        {
            _availableObjects.Clear();
            _availableObjects.UnionWith(SourcesPane.ResultBodies.Select(body => ((Guid?)body.Id, (string)null)));
            _availableObjects.UnionWith(SourcesPane.PlacedPortNames.Where(name => SourcesPane.GetPortPreview(name)?.Length >= 6)
                .Select(name => ((Guid?)null, name)));
            var nodeIds = new HashSet<Guid>(_shownConstructionModel?.Nodes.Select(node => node.Id) ?? Enumerable.Empty<Guid>());
            var ports = new HashSet<string>(SourcesPane.PlacedPortNames, StringComparer.Ordinal);
            _hiddenObjects.RemoveWhere(item => item.Body.HasValue ? !nodeIds.Contains(item.Body.Value) : !ports.Contains(item.Port));
            _visibilityScopes.Clear();
            foreach (var row in Constructions.Items.Cast<ConstructionRow>())
                BuildVisibilityScope(row);
        }

        private HashSet<(Guid? Body, string Port)> BuildVisibilityScope(ConstructionRow row)
        {
            var scope = new HashSet<(Guid?, string)>();
            if (row.IsConstruction && row.Node != null && _availableObjects.Contains((row.Node.Id, null)))
                scope.Add((row.Node.Id, null));
            if (row.PortRootName != null && _availableObjects.Contains((null, row.PortRootName)))
                scope.Add((null, row.PortRootName));
            foreach (var child in row.Inputs)
                scope.UnionWith(BuildVisibilityScope(child));
            _visibilityScopes[row] = scope;
            SetVisibilityState(row, scope);
            return scope;
        }

        private void SetVisibilityState(ConstructionRow row, HashSet<(Guid? Body, string Port)> scope)
        {
            int hidden = scope.Count(item => _hiddenObjects.Contains(item));
            row.VisibilityState = scope.Count == 0 ? "Unavailable" : hidden == 0 ? "Visible"
                : hidden == scope.Count ? "Hidden" : "Mixed";
        }

        private void ToggleVisibility(ConstructionRow row)
        {
            if (!_visibilityScopes.TryGetValue(row, out var scope) || scope.Count == 0)
                return;
            bool show = scope.Any(item => _hiddenObjects.Contains(item));
            // The clicked eye determines the direction; all selected rows share that action.
            ApplyVisibility(Constructions.HasMultipleSelection && Constructions.SelectedRows.Contains(row)
                ? SelectedVisibilityScope() : scope, show);
        }

        private bool IsDraftBodyVisible(Guid id)
        {
            if (!IsBodyVisible(id))
                return false;
            var scope = _visibilityScopes.FirstOrDefault(entry => entry.Key.IsConstruction && entry.Key.Node?.Id == id).Value;
            return scope == null || scope.Count == 0 || scope.Any(item => !_hiddenObjects.Contains(item));
        }

        private HashSet<(Guid? Body, string Port)> SelectedVisibilityScope()
        {
            var scope = new HashSet<(Guid?, string)>();
            foreach (var row in Constructions.SelectedRows)
                if (_visibilityScopes.TryGetValue(row, out var rowScope))
                    scope.UnionWith(rowScope);
            // A linked field can select a body or port without itself having an eye.
            scope.UnionWith(SelectedSceneBodies().Select(id => ((Guid?)id, (string)null)));
            scope.UnionWith(Constructions.SelectedRows.Where(row => row.PortName != null).Select(row => ((Guid?)null, row.PortName)));
            scope.IntersectWith(_availableObjects);
            return scope;
        }

        private HashSet<(Guid? Body, string Port)> ContextVisibilityScope(Guid? body, string port)
        {
            var selected = SelectedVisibilityScope();
            if (!body.HasValue && port == null)
                return selected.Count != 0 ? selected : new HashSet<(Guid?, string)>(_availableObjects);
            var clicked = (body, port);
            return selected.Contains(clicked) ? selected
                : _availableObjects.Contains(clicked) ? new HashSet<(Guid?, string)> { clicked }
                : new HashSet<(Guid?, string)>();
        }

        private (bool CanShow, bool CanHide) ContextVisibilityAvailability(Guid? body, string port)
        {
            var scope = ContextVisibilityScope(body, port);
            return (scope.Any(item => _hiddenObjects.Contains(item)), scope.Any(item => !_hiddenObjects.Contains(item)));
        }

        private void ChangeContextVisibility(Guid? body, string port, bool show) =>
            ApplyVisibility(ContextVisibilityScope(body, port), show);

        private void ChangeSelectedVisibility(bool show)
        {
            var scope = SelectedVisibilityScope();
            if (scope.Count == 0 && show)
                scope.UnionWith(_availableObjects);
            ApplyVisibility(scope, show);
        }

        private void ApplyVisibility(IEnumerable<(Guid? Body, string Port)> scope, bool show)
        {
            if (_closing || _closed)
                return;
            bool changed = false;
            foreach (var item in scope)
                if (_availableObjects.Contains(item))
                    changed |= show ? _hiddenObjects.Remove(item) : _hiddenObjects.Add(item);
            if (!changed)
                return;
            foreach (var entry in _visibilityScopes)
                SetVisibilityState(entry.Key, entry.Value);
            RefreshAcceptedGeometry();
            UpdateDraftPreview();
            RefreshSceneSelection();
            RefreshPortMarker();
        }
    }
}
