using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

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

        internal IReadOnlyDictionary<Guid, Rect3D> AcceptedBodyBounds()
        {
            var bounds = new Dictionary<Guid, Rect3D>();
            foreach (var body in _bodyIds.Values)
                bounds.Add(body.Id, body.Preview.Mesh.Bounds);
            return bounds;
        }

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

            var bounds = _measuredBounds;
            var corners = new Point3D[8];
            for (int i = 0; i < corners.Length; i++)
                corners[i] = new Point3D(bounds.X + ((i & 1) != 0 ? bounds.SizeX : 0),
                    bounds.Y + ((i & 2) != 0 ? bounds.SizeY : 0),
                    bounds.Z + ((i & 4) != 0 ? bounds.SizeZ : 0));

            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
                for (int corner = 0; corner < corners.Length; corner++)
                    for (int axis = 1; axis <= 4; axis <<= 1)
                        if ((corner & axis) == 0 &&
                            projection.TryProjectLine(corners[corner], corners[corner | axis], out var start, out var end))
                        {
                            context.BeginFigure(start, false, false);
                            context.LineTo(end, true, false);
                        }
            geometry.Freeze();
            BodyBoundsOutline.Data = geometry;
        }
    }
}
