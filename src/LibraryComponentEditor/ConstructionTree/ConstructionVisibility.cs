using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ConstructionTree
{
    // Owns presentation-only visibility and the mapping from tree branches to scene objects.
    // It never reads or writes a template or its undo history.
    internal sealed class ConstructionVisibility
    {
        private readonly HashSet<(Guid? Body, string Port)> _hidden = new HashSet<(Guid?, string)>();
        private readonly HashSet<(Guid? Body, string Port)> _available = new HashSet<(Guid?, string)>();
        private readonly Dictionary<ConstructionRow, HashSet<(Guid? Body, string Port)>> _scopes =
            new Dictionary<ConstructionRow, HashSet<(Guid?, string)>>();
        private readonly Dictionary<Guid, HashSet<(Guid? Body, string Port)>> _bodyScopes =
            new Dictionary<Guid, HashSet<(Guid?, string)>>();

        internal IEnumerable<(Guid? Body, string Port)> Available => _available;
        internal IEnumerable<(Guid? Body, string Port)> Visible => _available.Where(item => !_hidden.Contains(item));
        internal bool IsBodyVisible(Guid id) => !_hidden.Contains((id, null));
        internal bool IsPortVisible(string name) => !_hidden.Contains((null, name));
        internal bool IsHidden((Guid? Body, string Port) item) => _hidden.Contains(item);

        internal void Reset()
        {
            _hidden.Clear();
            _available.Clear();
            _scopes.Clear();
            _bodyScopes.Clear();
        }

        internal void Refresh(IEnumerable<ConstructionRow> roots, IEnumerable<Guid> resultBodies,
            IEnumerable<string> resolvedPorts, IEnumerable<Guid> existingNodes, IEnumerable<string> existingPorts)
        {
            _available.Clear();
            _available.UnionWith(resultBodies.Select(id => ((Guid?)id, (string)null)));
            _available.UnionWith(resolvedPorts.Select(name => ((Guid?)null, name)));
            var nodes = new HashSet<Guid>(existingNodes);
            var ports = new HashSet<string>(existingPorts, StringComparer.Ordinal);
            _hidden.RemoveWhere(item => item.Body.HasValue ? !nodes.Contains(item.Body.Value) : !ports.Contains(item.Port));
            _scopes.Clear();
            _bodyScopes.Clear();
            foreach (var row in roots)
                BuildScope(row);
        }

        private HashSet<(Guid? Body, string Port)> BuildScope(ConstructionRow row)
        {
            HashSet<(Guid? Body, string Port)> scope = null;
            if (row.IsConstruction && row.Node != null && _available.Contains((row.Node.Id, null)))
                scope = new HashSet<(Guid?, string)> { (row.Node.Id, null) };
            if (row.PortRootName != null && _available.Contains((null, row.PortRootName)))
            {
                if (scope == null)
                    scope = new HashSet<(Guid?, string)>();
                scope.Add((null, row.PortRootName));
            }
            foreach (var child in row.Inputs)
            {
                var childScope = BuildScope(child);
                if (childScope == null)
                    continue;
                if (scope == null)
                    scope = new HashSet<(Guid?, string)>();
                scope.UnionWith(childScope);
            }
            if (scope == null)
            {
                row.VisibilityState = "Unavailable";
                return null;
            }
            _scopes[row] = scope;
            if (row.IsConstruction && row.Node != null && !_bodyScopes.ContainsKey(row.Node.Id))
                _bodyScopes.Add(row.Node.Id, scope);
            UpdateRow(row, scope);
            return scope;
        }

        private void UpdateRow(ConstructionRow row, HashSet<(Guid? Body, string Port)> scope)
        {
            // Shift/Rotate describe operations on an existing body, not another
            // independently visible body. Keep their branch scope for parent eyes
            // and selection shortcuts, but do not display a duplicate eye.
            if (LuaPrimitiveSignatures.IsTransform(row.Node?.Operation))
            {
                row.VisibilityState = "Unavailable";
                return;
            }
            int hidden = scope.Count(IsHidden);
            row.VisibilityState = scope.Count == 0 ? "Unavailable" : hidden == 0 ? "Visible"
                : hidden == scope.Count ? "Hidden" : "Mixed";
        }

        internal IReadOnlyCollection<(Guid? Body, string Port)> ScopeFor(ConstructionRow row) =>
            _scopes.TryGetValue(row, out var scope) ? (IReadOnlyCollection<(Guid?, string)>)scope : Array.Empty<(Guid?, string)>();

        internal bool IsDraftBodyVisible(Guid id) => IsBodyVisible(id)
            && (!_bodyScopes.TryGetValue(id, out var scope) || scope.Count == 0 || scope.Any(item => !IsHidden(item)));

        internal HashSet<(Guid? Body, string Port)> SelectedScope(IEnumerable<ConstructionRow> selectedRows,
            IEnumerable<Guid> selectedBodies)
        {
            var rows = selectedRows.ToArray();
            // Linked fields can select an object without themselves displaying an eye.
            var scope = SceneScope(selectedBodies, rows.Where(row => row.PortName != null).Select(row => row.PortName));
            foreach (var row in rows)
                scope.UnionWith(ScopeFor(row));
            return scope;
        }

        internal HashSet<(Guid? Body, string Port)> SceneScope(IEnumerable<Guid> bodies, IEnumerable<string> ports)
        {
            var scope = new HashSet<(Guid?, string)>(bodies.Select(id => ((Guid?)id, (string)null)));
            scope.UnionWith(ports.Select(name => ((Guid?)null, name)));
            scope.IntersectWith(_available);
            return scope;
        }

        internal HashSet<(Guid? Body, string Port)> ContextScope(HashSet<(Guid? Body, string Port)> selection,
            Guid? body, string port, bool hasSelection)
        {
            if (!body.HasValue && port == null)
                return hasSelection ? selection : new HashSet<(Guid?, string)>(_available);
            var clicked = (body, port);
            return selection.Contains(clicked) ? selection
                : _available.Contains(clicked) ? new HashSet<(Guid?, string)> { clicked }
                : new HashSet<(Guid?, string)>();
        }

        internal bool Apply(IEnumerable<(Guid? Body, string Port)> scope, bool show)
        {
            bool changed = false;
            foreach (var item in scope)
                if (_available.Contains(item))
                    changed |= show ? _hidden.Remove(item) : _hidden.Add(item);
            if (changed)
                foreach (var entry in _scopes)
                    UpdateRow(entry.Key, entry.Value);
            return changed;
        }
    }
}
