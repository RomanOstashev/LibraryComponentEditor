using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private Rect3D _measuredBounds = Rect3D.Empty;

        internal static bool ValidBodyBounds(Rect3D bounds) => !bounds.IsEmpty
            && NumericValue.IsFinite(bounds.X) && NumericValue.IsFinite(bounds.Y) && NumericValue.IsFinite(bounds.Z)
            && NumericValue.IsFinite(bounds.SizeX) && NumericValue.IsFinite(bounds.SizeY) && NumericValue.IsFinite(bounds.SizeZ)
            && NumericValue.IsFinite(bounds.X + bounds.SizeX) && NumericValue.IsFinite(bounds.Y + bounds.SizeY)
            && NumericValue.IsFinite(bounds.Z + bounds.SizeZ);

        internal void ShowBodyBounds(Rect3D bounds)
        {
            _measuredBounds = ValidBodyBounds(bounds) ? bounds : Rect3D.Empty;
            BodyBoundsLegend.Visibility = _measuredBounds.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
            if (!_measuredBounds.IsEmpty)
                BodyBoundsDimensions.Text = string.Format(CultureInfo.CurrentCulture,
                    "X: {0:G9} мм   Y: {1:G9} мм   Z: {2:G9} мм",
                    bounds.SizeX, bounds.SizeY, bounds.SizeZ);
            else
                BodyBoundsDimensions.Text = string.Empty;
            RefreshBodyBounds(GetGuideProjection());
        }

        private void RefreshBodyBounds(ViewportProjection projection)
        {
            if (projection == null || _measuredBounds.IsEmpty)
            {
                BodyBoundsOutline.Data = Geometry.Empty;
                return;
            }

            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
                foreach (var edge in AxisAlignedBoxEdges.Enumerate(_measuredBounds))
                    if (projection.TryProjectLine(edge.Start, edge.End, out var start, out var end))
                    {
                        context.BeginFigure(start, false, false);
                        context.LineTo(end, true, false);
                    }
            geometry.Freeze();
            BodyBoundsOutline.Data = geometry;
        }
    }
}
