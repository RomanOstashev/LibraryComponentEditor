using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private Rect3D _localBasisBounds = Rect3D.Empty;
        private readonly Dictionary<Guid, LocalBasisGuide> _basisGuides = new Dictionary<Guid, LocalBasisGuide>();
        private readonly HashSet<Guid> _selectedBases = new HashSet<Guid>();

        internal void ShowLocalBases(IEnumerable<(Guid? Root, string Name, double[] Values)> bases, IEnumerable<Guid> selected)
        {
            var xs = new Point3DCollection();
            var ys = new Point3DCollection();
            var zs = new Point3DCollection();
            _localBasisBounds = Rect3D.Empty;
            var valid = new HashSet<Guid>();
            foreach (var basis in bases)
            {
                var values = basis.Values;
                if (!PlacementBasis.TryAxes(values, out var x, out var y, out var z))
                    continue;
                var origin = new Point3D(values[0], values[1], values[2]);
                _localBasisBounds.Union(origin);
                var endX = AddAxis(xs, origin, x);
                var endY = AddAxis(ys, origin, y);
                var endZ = AddAxis(zs, origin, z);
                // The unsaved draft has no semantic identity and no pickable marker.
                if (basis.Root is Guid root)
                {
                    valid.Add(root);
                    if (!_basisGuides.TryGetValue(root, out var guide))
                    {
                        guide = new LocalBasisGuide(BasisMarkersOverlay);
                        _basisGuides.Add(root, guide);
                    }
                    guide.SetPlacement(basis.Name, new[] { origin, endX, origin, endY, origin, endZ });
                }
            }

            foreach (var id in _basisGuides.Keys.Where(id => !valid.Contains(id)).ToArray())
            {
                _basisGuides[id].RemoveFrom(BasisMarkersOverlay);
                _basisGuides.Remove(id);
            }
            ClearUnavailableGuideHover();
            LocalBasisX.Points = xs;
            LocalBasisY.Points = ys;
            LocalBasisZ.Points = zs;
            SelectLocalBases(selected);
            RefreshBasisGuides(GetGuideProjection());
            UpdateFitModelAvailability();
        }

        internal void SelectLocalBases(IEnumerable<Guid> selected)
        {
            _selectedBases.Clear();
            _selectedBases.UnionWith(selected);
            var outline = new Point3DCollection();
            foreach (var entry in _basisGuides)
            {
                bool isSelected = _selectedBases.Contains(entry.Key);
                entry.Value.SetSelected(GetSelectedGuideBrush(), isSelected);
                if (isSelected)
                    foreach (var point in entry.Value.Segments)
                        outline.Add(point);
            }
            outline.Freeze();
            LocalBasisOutline.Points = outline;
        }

        private void RefreshBasisGuides(ViewportProjection projection)
        {
            foreach (var guide in _basisGuides.Values)
                guide.Refresh(projection);
        }

        private void ShowBasisGhost(double[] values)
        {
            var xs = new Point3DCollection();
            var ys = new Point3DCollection();
            var zs = new Point3DCollection();
            if (PlacementBasis.TryAxes(values, out var x, out var y, out var z))
            {
                var origin = new Point3D(values[0], values[1], values[2]);
                AppendAxis(xs, origin, x);
                AppendAxis(ys, origin, y);
                AppendAxis(zs, origin, z);
            }
            BasisGhostX.Points = xs;
            BasisGhostY.Points = ys;
            BasisGhostZ.Points = zs;
        }

        internal static double[] BasisPointFrameValues(Point3D hit, Vector3D? normal, double[] gridFrame)
        {
            if (normal.HasValue)
                return PointFrameValues(hit, normal.Value);
            if (gridFrame == null)
                return null;
            var values = (double[])gridFrame.Clone();
            values[0] = Math.Round(hit.X, 3);
            values[1] = Math.Round(hit.Y, 3);
            values[2] = Math.Round(hit.Z, 3);
            return values;
        }

        internal static double[] PointFrameValues(Point3D hit, Vector3D normal)
        {
            // Project a stable world axis onto the tangent plane for the local X direction.
            var reference = Math.Abs(normal.X) < 0.9 ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0);
            var tangent = reference - Vector3D.DotProduct(reference, normal) * normal;
            tangent.Normalize();
            return new[] { Math.Round(hit.X, 3), Math.Round(hit.Y, 3), Math.Round(hit.Z, 3),
                normal.X, normal.Y, normal.Z, tangent.X, tangent.Y, tangent.Z };
        }

        private Point3D AddAxis(Point3DCollection points, Point3D origin, double[] direction)
        {
            var end = AppendAxis(points, origin, direction);
            _localBasisBounds.Union(end);
            return end;
        }

        private static Point3D AppendAxis(Point3DCollection points, Point3D origin, double[] direction)
        {
            var end = origin + PlacementBasis.AxisPreviewLength *
                new Vector3D(direction[0], direction[1], direction[2]);
            points.Add(origin);
            points.Add(end);
            return end;
        }
    }
}
