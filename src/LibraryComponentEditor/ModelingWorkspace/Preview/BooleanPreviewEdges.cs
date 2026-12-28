using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.ModelingWorkspace
{
    // Collect boundary lines from paired triangle edges. The render mesh and
    // kernel topology are built separately; surface provenance and inherited
    // seam visibility belong only to this stage.
    internal sealed class BooleanPreviewEdges
    {
        private const double CoplanarDot = 1 - 1e-10;
        private static readonly double TangentDot = Math.Cos(Math.PI / 18);

        private readonly NativeBooleanResult _result;
        private readonly Point3D[] _points;
        private readonly Dictionary<(int A, int B), (Vector3D Normal, int Surface)> _adjacent =
            new Dictionary<(int A, int B), (Vector3D Normal, int Surface)>();
        private readonly Point3DCollection _sharpEdges = new Point3DCollection();
        private readonly Dictionary<(int A, int B, bool Visible), Point3DCollection> _tangentEdges =
            new Dictionary<(int A, int B, bool Visible), Point3DCollection>();
        private readonly ILookup<(int A, int B), TangentSeam>[] _inheritedSeams;

        internal BooleanPreviewEdges(NativeBooleanResult result, Point3D[] points, PrimitivePreview left, PrimitivePreview right)
        {
            _result = result;
            _points = points;
            _inheritedSeams = new[] { left.TangentSeams.ToLookup(seam => seam.Surfaces),
                right.TangentSeams.ToLookup(seam => seam.Surfaces) };
        }

        internal void AddTriangle(int a, int b, int c, Vector3D normal, int surface)
        {
            MarkEdge(a, b, normal, surface);
            MarkEdge(b, c, normal, surface);
            MarkEdge(c, a, normal, surface);
        }

        internal Point3DCollection CompleteSharpEdges()
        {
            foreach (var edge in _adjacent.Keys)
            {
                _sharpEdges.Add(_points[edge.A]);
                _sharpEdges.Add(_points[edge.B]);
            }
            return _sharpEdges;
        }

        internal TangentSeam[] TangentSeams() => _tangentEdges.Select(group =>
            new TangentSeam((group.Key.A, group.Key.B), group.Value, group.Key.Visible)).ToArray();

        private void MarkEdge(int a, int b, Vector3D normal, int surface)
        {
            var key = (Math.Min(a, b), Math.Max(a, b));
            if (!_adjacent.TryGetValue(key, out var previous))
            {
                _adjacent[key] = (normal, surface);
                return;
            }
            _adjacent.Remove(key);
            // Only draw edges between distinct source faces; triangles within
            // a curved patch are never CAD edges, even if their normals vary.
            if (previous.Surface == surface)
                return;
            var inherited = InheritedSeam(previous.Surface, surface, _points[a], _points[b]);
            double dot = Vector3D.DotProduct(previous.Normal, normal);
            if (inherited == null && dot >= CoplanarDot)
                return; // A merged coplanar surface subdivision is not an edge.

            bool curved = ((previous.Surface | surface) & 1) != 0;
            // The native kernel gives us real boundary provenance, but not
            // analytic tangency. Newly created curved junctions use the
            // mesh's 10-degree tolerance; inherited seam fragments retain
            // their classification after clipping or an affine transform.
            if (inherited != null || curved && dot >= TangentDot)
            {
                var pair = TangentSeam.Pair(previous.Surface, surface);
                var group = (pair.A, pair.B, inherited?.Visible ?? true);
                if (!_tangentEdges.TryGetValue(group, out var seam))
                    _tangentEdges[group] = seam = new Point3DCollection();
                seam.Add(_points[a]);
                seam.Add(_points[b]);
            }
            else
            {
                _sharpEdges.Add(_points[a]);
                _sharpEdges.Add(_points[b]);
            }
        }

        private TangentSeam InheritedSeam(int surfaceA, int surfaceB, Point3D a, Point3D b)
        {
            // Compact output IDs are unique between operands. Only two
            // surfaces from the same operand can belong to an inherited
            // seam, and clipping must leave the new line on that seam.
            var sourceA = _result.SurfaceOrigin(surfaceA);
            var sourceB = _result.SurfaceOrigin(surfaceB);
            if (sourceA.Operand != sourceB.Operand)
                return null;
            var pair = TangentSeam.Pair(sourceA.Surface, sourceB.Surface);
            TangentSeam hidden = null;
            foreach (var seam in _inheritedSeams[sourceA.Operand][pair])
            {
                if (!seam.CoversSegment(a, b))
                    continue;
                // In an ambiguous overlap, retaining visibility is safer
                // than hiding a new/visible piece. A partially covered
                // merged edge also falls back to default classification.
                if (seam.Visible)
                    return seam;
                hidden = seam;
            }
            return hidden;
        }
    }
}
