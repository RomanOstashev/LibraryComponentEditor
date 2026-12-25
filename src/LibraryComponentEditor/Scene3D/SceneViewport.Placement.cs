using System.Collections.Generic;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private Rect3D _localBasisBounds = Rect3D.Empty;

        internal void ShowLocalBasis(double[] values) => ShowLocalBases(new[] { values });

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

        private void AddAxis(Point3DCollection points, Point3D origin, double[] direction)
        {
            var end = origin + PlacementBasis.AxisPreviewLength *
                new Vector3D(direction[0], direction[1], direction[2]);
            points.Add(origin);
            points.Add(end);
            _localBasisBounds.Union(end);
        }
    }
}
