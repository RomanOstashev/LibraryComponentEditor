using System;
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
        private Guid? _measuredBody;
        private SolidRecipe _boundsRecipe;
        private Rect3D _recipeBounds = Rect3D.Empty;

        // Measure the unique selected terminal, not the pre-transform primitive
        // edited by the parameter card. A historical operand is measurable only
        // while its consuming result and its own selection outline are visible.
        private Guid? BoundsCommandTarget()
        {
            var selected = SelectedSolidActionSource();
            return selected.HasValue && _shownConstructionModel?.Nodes.Any(node => node.Id == selected.Value && node.Output == ConstructionOutput.Solid) == true
                ? selected : null;
        }

        private Rect3D BoundsFor(Guid? id)
        {
            var draft = ModelingDraft.Draft;
            if (!id.HasValue || !CanRunModelingAction || SourcesPane.VisualizationDiagnostic != null
                || draft != null && !draft.TargetId.HasValue || !IsBodyVisible(id.Value))
                return Rect3D.Empty;

            if (!_shownConstructionModel.ResultSolids.Any(node => node.Id == id.Value)
                && !GetBooleanOperands(visibleOnly: true).Any(node => node.Id == id.Value))
                return Rect3D.Empty;

            var recipe = SourcesPane.GetDisplayedBody(id.Value);
            if (!ReferenceEquals(recipe, _boundsRecipe))
            {
                _boundsRecipe = recipe;
                // Reuse the same evaluated recipe/mesh renderer as the scene,
                // including its tessellation and evaluated trial parameters.
                var preview = PrimitivePreview.FromRecipe(recipe);
                _recipeBounds = preview == null || preview.IsEmpty ? Rect3D.Empty : preview.Mesh.Bounds;
            }
            return Scene3D.SceneViewport.ValidBodyBounds(_recipeBounds) ? _recipeBounds : Rect3D.Empty;
        }

        private void UpdateBodyBoundsCommand()
        {
            var id = BoundsCommandTarget();
            var bounds = BoundsFor(id);
            if (_measuredBody != id || bounds.IsEmpty)
                _measuredBody = null;
            if (!id.HasValue)
            {
                _boundsRecipe = null;
                _recipeBounds = Rect3D.Empty;
            }
            Scene.ShowBodyBounds(_measuredBody.HasValue ? bounds : Rect3D.Empty);
            BodyBoundsButton.IsEnabled = !bounds.IsEmpty;
            BodyBoundsButton.ToolTip = _measuredBody.HasValue ? "Скрыть габариты тела" : "Показать габариты тела";
        }

        private void ToggleBodyBounds(object sender, RoutedEventArgs args)
        {
            var id = BoundsCommandTarget();
            _measuredBody = BoundsFor(id).IsEmpty || _measuredBody == id ? null : id;
            UpdateBodyBoundsCommand();
        }
    }
}
