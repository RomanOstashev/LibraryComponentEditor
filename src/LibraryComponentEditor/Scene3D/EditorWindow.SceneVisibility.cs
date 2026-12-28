using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ConstructionTree;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private readonly ConstructionVisibility _visibility = new ConstructionVisibility();
        private bool IsBodyVisible(Guid id) => _visibility.IsBodyVisible(id);
        private bool IsPortVisible(string name) => _visibility.IsPortVisible(name);
        private bool IsDraftBodyVisible(Guid id) => _visibility.IsDraftBodyVisible(id);

        private void InitializeSceneVisibility()
        {
            Constructions.VisibilityRequested += ToggleVisibility;
            Scene.VisibilityAvailability = ContextVisibilityAvailability;
            Scene.VisibilityRequested += ChangeContextVisibility;
            Scene.VisibilityGestureEnded += EndScenePresentationInput;
        }

        private void ResetSceneVisibility() => _visibility.Reset();

        private void RefreshVisibilityRows()
        {
            var placed = SourcesPane.PlacedPortNames;
            _visibility.Refresh(Constructions.Items.Cast<ConstructionRow>(), SourcesPane.ResultBodies.Select(body => body.Id).Concat(ResolvedBasisRoots()),
                placed.Where(name => SourcesPane.GetPortPreview(name)?.Length >= 6),
                _shownConstructionModel?.Nodes.Select(node => node.Id) ?? Enumerable.Empty<Guid>(), placed);
        }

        private void ToggleVisibility(ConstructionRow row)
        {
            var scope = _visibility.ScopeFor(row);
            if (scope.Count == 0)
                return;
            bool show = scope.Any(_visibility.IsHidden);
            // The clicked eye determines the direction; all selected rows share that action.
            ApplyVisibility(Constructions.HasMultipleSelection && Constructions.SelectedRows.Contains(row)
                ? SelectedVisibilityScope() : scope, show);
        }

        private HashSet<(Guid? Body, string Port)> SelectedVisibilityScope() =>
            _visibility.SelectedScope(Constructions.SelectedRows, SelectedSceneBodies().Concat(SelectedBasisRoots()));

        private HashSet<(Guid? Body, string Port)> SelectedSceneVisibilityScope() =>
            _visibility.SceneScope(SelectedSceneBodies().Concat(SelectedBasisRoots()), Constructions.SelectedRows.Where(row => row.PortName != null).Select(row => row.PortName));

        private HashSet<(Guid? Body, string Port)> ContextVisibilityScope(Guid? body, string port) =>
            _visibility.ContextScope(SelectedSceneVisibilityScope(), body, port, !Constructions.HasNoSelection);

        private (bool CanShow, bool CanHide) ContextVisibilityAvailability(Guid? body, string port)
        {
            var scope = ContextVisibilityScope(body, port);
            return (scope.Any(_visibility.IsHidden), scope.Any(item => !_visibility.IsHidden(item)));
        }

        private void ChangeContextVisibility(Guid? body, string port, bool show) =>
            ApplyVisibility(ContextVisibilityScope(body, port), show);

        private void ChangeSelectedVisibility(bool show) => ChangeVisibilityScope(SelectedVisibilityScope(), show);

        private void ChangeSceneSelectedVisibility(bool show) => ChangeVisibilityScope(SelectedSceneVisibilityScope(), show);

        private void ChangeVisibilityScope(HashSet<(Guid? Body, string Port)> scope, bool show)
        {
            if (Constructions.HasNoSelection && show)
                scope.UnionWith(_visibility.Available);
            ApplyVisibility(scope, show);
        }

        private void SelectAllVisibleSceneObjects()
        {
            var visible = _visibility.Visible.ToArray();
            var model = _shownConstructionModel;
            var ids = model == null ? Enumerable.Empty<Guid>() : visible.Where(item => item.Body.HasValue)
                .Select(item => model.GetSceneSelectionRoot(model.GetNode(item.Body.Value)).Id);
            Constructions.SelectSceneRows(ids, visible.Where(item => item.Port != null).Select(item => item.Port));
        }

        private void ApplyVisibility(IEnumerable<(Guid? Body, string Port)> scope, bool show)
        {
            if (_closing || _closed || !_visibility.Apply(scope, show))
                return;
            RefreshAcceptedGeometry();
            RefreshSceneSelection();
            // Draft geometry and its guides are the final presentation layer.
            // Selection refresh must not overwrite an uncommitted fixed point.
            UpdateDraftPreview();
            RefreshPortMarker();
        }
    }
}
