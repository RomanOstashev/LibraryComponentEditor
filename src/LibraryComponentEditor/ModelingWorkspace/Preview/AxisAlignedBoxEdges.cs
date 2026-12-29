using System.Collections.Generic;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal static class AxisAlignedBoxEdges
    {
        internal static IEnumerable<(Point3D Start, Point3D End)> Enumerate(Rect3D bounds)
        {
            var corners = new Point3D[8];
            for (int i = 0; i < corners.Length; i++)
                corners[i] = new Point3D(bounds.X + ((i & 1) != 0 ? bounds.SizeX : 0),
                    bounds.Y + ((i & 2) != 0 ? bounds.SizeY : 0),
                    bounds.Z + ((i & 4) != 0 ? bounds.SizeZ : 0));

            for (int axis = 1; axis <= 4; axis <<= 1)
                for (int i = 0; i < corners.Length; i++)
                    if ((i & axis) == 0)
                        yield return (corners[i], corners[i | axis]);
        }
    }
}
