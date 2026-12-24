using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private Rect3D _localBasisBounds = Rect3D.Empty;

        internal void ShowLocalBasis(double[] values)
        {
            if (!PlacementBasis.TryAxes(values, out var x, out var y, out var z))
            {
                LocalBasisX.Points = new Point3DCollection();
                LocalBasisY.Points = new Point3DCollection();
                LocalBasisZ.Points = new Point3DCollection();
                _localBasisBounds = Rect3D.Empty;
                UpdateFitModelAvailability();
                return;
            }
            var origin = new Point3D(values[0], values[1], values[2]);
            LocalBasisX.Points = Axis(x);
            LocalBasisY.Points = Axis(y);
            LocalBasisZ.Points = Axis(z);
            _localBasisBounds = Rect3D.Empty;
            foreach (var endpoint in new[] { origin, LocalBasisX.Points[1], LocalBasisY.Points[1], LocalBasisZ.Points[1] })
                _localBasisBounds.Union(endpoint);
            UpdateFitModelAvailability();
            Point3DCollection Axis(double[] v) => new Point3DCollection { origin,
                origin + PlacementBasis.AxisPreviewLength * new Vector3D(v[0], v[1], v[2]) };
        }
    }
}
