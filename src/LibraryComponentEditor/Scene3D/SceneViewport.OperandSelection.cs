using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private Point3DCollection _operandSelectionEdges = new Point3DCollection();
        private Rect3D _operandSelectionBounds = Rect3D.Empty;

        // This is a non-interactive, screen-space X-ray outline, not another scene body.
        // It intentionally remains visible through the final result and cannot be hit-tested.
        internal void ShowOperandSelection(IEnumerable<PrimitivePreview> previews)
        {
            var meshes = previews.Where(preview => preview != null && !preview.IsEmpty).Distinct().ToArray();
            _operandSelectionEdges = new Point3DCollection(meshes.SelectMany(preview => preview.Edges));
            _operandSelectionEdges.Freeze();
            _operandSelectionBounds = Rect3D.Empty;
            foreach (var mesh in meshes)
                _operandSelectionBounds.Union(mesh.Mesh.Bounds);
            RefreshOperandOutline(GetGuideProjection());
            UpdateFitModelAvailability();
        }

        private void RefreshOperandOutline(ViewportProjection projection)
        {
            if (projection == null || _operandSelectionEdges.Count == 0)
            {
                OperandSelectionOutline.Data = Geometry.Empty;
                return;
            }

            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
                for (int i = 0; i + 1 < _operandSelectionEdges.Count; i += 2)
                    if (projection.TryProjectLine(_operandSelectionEdges[i], _operandSelectionEdges[i + 1], out var start, out var end))
                    {
                        context.BeginFigure(start, false, false);
                        context.LineTo(end, true, false);
                    }
            geometry.Freeze();
            OperandSelectionOutline.Data = geometry;
        }
    }
}
