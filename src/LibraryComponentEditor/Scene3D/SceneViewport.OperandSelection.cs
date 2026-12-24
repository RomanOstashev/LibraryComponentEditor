using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private Point3D[][] _operandSelectionPaths = new Point3D[0][];
        private Rect3D _operandSelectionBounds = Rect3D.Empty;

        // This is a non-interactive, screen-space X-ray outline, not another scene body.
        // It intentionally remains visible through the final result and cannot be hit-tested.
        internal void ShowOperandSelection(IEnumerable<PrimitivePreview> previews)
        {
            var meshes = previews.Where(preview => preview != null && !preview.IsEmpty).Distinct().ToArray();
            _operandSelectionPaths = meshes.SelectMany(preview => OutlinePaths(preview.SelectionEdges)).ToArray();
            _operandSelectionBounds = Rect3D.Empty;
            foreach (var mesh in meshes)
                _operandSelectionBounds.Union(mesh.Mesh.Bounds);
            RefreshOperandOutline(GetGuideProjection());
            UpdateFitModelAvailability();
        }

        // Edge pairs come from both procedural primitives and kernel crease
        // extraction. Walk degree-two chains, then closed loops. Branch vertices
        // end a path so unrelated edges never acquire a connecting stroke.
        private static IEnumerable<Point3D[]> OutlinePaths(Point3DCollection edges)
        {
            var adjacent = new Dictionary<Point3D, List<int>>();
            var visited = new bool[edges.Count / 2];
            for (int i = 0; i < visited.Length; i++)
            {
                AddEndpoint(edges[2 * i], i);
                AddEndpoint(edges[2 * i + 1], i);
            }

            foreach (var vertex in adjacent.Where(pair => pair.Value.Count != 2))
                foreach (var edge in vertex.Value)
                    if (!visited[edge])
                        yield return Walk(vertex.Key, edge);

            for (int i = 0; i < visited.Length; i++)
                if (!visited[i])
                    yield return Walk(edges[2 * i], i);

            void AddEndpoint(Point3D point, int edge)
            {
                if (!adjacent.TryGetValue(point, out var entries))
                    adjacent.Add(point, entries = new List<int>());
                entries.Add(edge);
            }

            Point3D[] Walk(Point3D point, int edge)
            {
                var path = new List<Point3D> { point };
                while (!visited[edge])
                {
                    visited[edge] = true;
                    point = edges[2 * edge] == point ? edges[2 * edge + 1] : edges[2 * edge];
                    path.Add(point);
                    var next = adjacent[point];
                    if (next.Count != 2)
                        break;
                    edge = next[0] == edge ? next[1] : next[0];
                }
                return path.ToArray();
            }
        }

        private void RefreshOperandOutline(ViewportProjection projection)
        {
            if (projection == null || _operandSelectionPaths.Length == 0)
            {
                OperandSelectionOutline.Data = Geometry.Empty;
                return;
            }

            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
                foreach (var path in _operandSelectionPaths)
                {
                    Point? previousEnd = null;
                    for (int i = 1; i < path.Length; i++)
                    {
                        if (!projection.TryProjectLine(path[i - 1], path[i], out var start, out var end))
                        {
                            previousEnd = null;
                            continue;
                        }
                        // Continue the dash phase through short tessellation segments.
                        // Frustum clipping can introduce gaps; never bridge them.
                        if (!previousEnd.HasValue || (start - previousEnd.Value).LengthSquared > 1e-8)
                            context.BeginFigure(start, false, false);
                        context.LineTo(end, true, false);
                        previousEnd = end;
                    }
                }
            geometry.Freeze();
            OperandSelectionOutline.Data = geometry;
        }
    }
}
