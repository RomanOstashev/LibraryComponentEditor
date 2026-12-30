using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private bool _showBodyBounds;
        // Only recipes not already rendered in the accepted scene or operand
        // overlay need their own bounds cache (for example a clean edit card).
        private readonly Dictionary<SolidRecipe, Rect3D> _fallbackBodyBounds =
            new Dictionary<SolidRecipe, Rect3D>();

        private void ResetBodyBounds()
        {
            _showBodyBounds = false;
            _fallbackBodyBounds.Clear();
        }

        private Rect3D BoundsForSelection()
        {
            var model = _shownConstructionModel;
            if (model == null || SourcesPane.VisualizationDiagnostic != null)
            {
                _fallbackBodyBounds.Clear();
                return Rect3D.Empty;
            }

            var fallback = new HashSet<SolidRecipe>();
            var bounds = Rect3D.Empty;
            foreach (var body in BodiesForMeasurement(model))
            {
                var bodyBounds = BoundsForBody(body.Id, body.Shape, fallback);
                if (Scene3D.SceneViewport.ValidBodyBounds(bodyBounds))
                    bounds.Union(bodyBounds);
            }
            foreach (var recipe in _fallbackBodyBounds.Keys.Where(recipe => !fallback.Contains(recipe)).ToArray())
                _fallbackBodyBounds.Remove(recipe);

            return Scene3D.SceneViewport.ValidBodyBounds(bounds) ? bounds : Rect3D.Empty;
        }

        private IEnumerable<(Guid Id, SolidRecipe Shape)> BodiesForMeasurement(ConstructionModel model)
        {
            var selected = SelectedBodyTerminals();
            if (!Constructions.HasMultipleSelection && _pickedSolid.HasValue)
            {
                selected.Clear();
                selected.Add(_pickedSolid.Value);
            }

            // Do not fall back to all bodies when only a hidden or unpublished
            // solid is selected. Ports, bases and non-solid rows select no solid.
            bool hasSolidSelection = selected.Count != 0 || Constructions.SelectedRows.Any(row =>
                row.PortName == null && row.SceneSelectionNodeId is Guid id &&
                model.Nodes.Any(node => node.Id == id && node.Output == ConstructionOutput.Solid));

            // Without a solid selection, use only published results, never their
            // consumed operands. A selected operand can be measured if its
            // historical selection outline is visible in the viewport.
            var bodies = SourcesPane.ResultBodies.Where(body => IsBodyVisible(body.Id)
                && (!hasSolidSelection || selected.Contains(body.Id)));
            if (hasSolidSelection)
                bodies = bodies.Concat(GetBooleanOperands(visibleOnly: true)
                    .Where(node => selected.Contains(node.Id) && IsBodyVisible(node.Id))
                    .Select(node => (Id: node.Id, Shape: SourcesPane.GetDisplayedBody(node.Id))));
            return bodies;
        }

        private Rect3D BoundsForBody(Guid id, SolidRecipe recipe, HashSet<SolidRecipe> fallback)
        {
            if (recipe == null)
                return Rect3D.Empty;

            // Reuse the same evaluated mesh already rendered in the scene. The
            // recipe identity also protects against a stale mesh during refresh.
            if (TryGetAcceptedRecipePreview(id, recipe, out var rendered))
                return rendered?.Mesh.Bounds ?? Rect3D.Empty;

            if (_operandSelectionCache.TryGetValue(recipe, out var operand))
                return operand == null || operand.IsEmpty ? Rect3D.Empty : operand.Mesh.Bounds;

            fallback.Add(recipe);
            if (!_fallbackBodyBounds.TryGetValue(recipe, out var result))
            {
                var preview = PrimitivePreview.FromRecipe(recipe);
                _fallbackBodyBounds[recipe] = result = preview == null || preview.IsEmpty ? Rect3D.Empty : preview.Mesh.Bounds;
            }
            return result;
        }

        private bool IsBodyBoundsSuspended()
        {
            var draft = ModelingDraft.Draft;
            return !CanRunModelingAction || draft != null && !draft.TargetId.HasValue && !draft.IsPort;
        }

        private void UpdateBodyBoundsCommand()
        {
            // Editable ghost geometry is not the accepted mesh. Hide stale
            // measurements while editing, but keep the user's toggle intent
            // until the applied/cancelled model can be measured again.
            bool suspended = IsBodyBoundsSuspended();
            if (suspended)
                _fallbackBodyBounds.Clear();
            var bounds = suspended ? Rect3D.Empty : BoundsForSelection();
            if (!suspended && bounds.IsEmpty)
                _showBodyBounds = false;

            Scene.ShowBodyBounds(_showBodyBounds ? bounds : Rect3D.Empty);
            BodyBoundsButton.IsEnabled = !bounds.IsEmpty;
            _toolbarShortcuts.SetCaption(BodyBoundsButton, _showBodyBounds ? "Скрыть габариты"
                : "Показать габариты выделенных видимых тел. Без выбора тела: все видимые результаты");
        }

        private void ToggleBodyBounds(object sender, RoutedEventArgs args)
        {
            if (!BodyBoundsButton.IsEnabled)
                return;
            _showBodyBounds = !_showBodyBounds;
            UpdateBodyBoundsCommand();
        }
    }
}
