using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private Rect3D _localBasisBounds = Rect3D.Empty;

        internal void ShowLocalBases(IEnumerable<double[]> bases)
        {
            var xs = new Point3DCollection();
            var ys = new Point3DCollection();
            var zs = new Point3DCollection();
            _localBasisBounds = Rect3D.Empty;
            foreach (var values in bases)
            {
                if (!PlacementBasis.TryAxes(values, out var x, out var y, out var z))
                    continue;
                var origin = new Point3D(values[0], values[1], values[2]);
                _localBasisBounds.Union(origin);
                AddAxis(xs, origin, x);
                AddAxis(ys, origin, y);
                AddAxis(zs, origin, z);
            }
            LocalBasisX.Points = xs;
            LocalBasisY.Points = ys;
            LocalBasisZ.Points = zs;
            UpdateFitModelAvailability();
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

        private void AddAxis(Point3DCollection points, Point3D origin, double[] direction)
        {
            _localBasisBounds.Union(AppendAxis(points, origin, direction));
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
