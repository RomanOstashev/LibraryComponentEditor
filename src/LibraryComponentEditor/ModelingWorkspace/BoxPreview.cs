using System;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal static class BoxPreview
    {
        internal static ConstructionDraft CreateDraft(string sourceText, Guid? targetId = null, double[] initial = null)
        {
            return new ConstructionDraft(sourceText, targetId, Build,
                CreateFields(initial ?? new double[] { 100, 100, 100, 0, 0, 0 }));
        }

        internal static DraftField[] CreateFields(double[] values) => new[]
        {
            new DraftField("Размер X", values[0], true), new DraftField("Размер Y", values[1], true),
            new DraftField("Размер Z", values[2], true), new DraftField("X основания", values[3], false),
            new DraftField("Y основания", values[4], false), new DraftField("Z основания", values[5], false)
        };

        internal static MeshGeometry3D Build(double[] values)
        {
            double x = values[0], y = values[1], z = values[2];
            if (x <= 0 || y <= 0 || z <= 0)
                return null;
            double cx = values[3], cy = values[4], baseZ = values[5];
            double minX = cx - x / 2, maxX = cx + x / 2;
            double minY = cy - y / 2, maxY = cy + y / 2;
            double maxZ = baseZ + z;
            if (minX >= maxX || minY >= maxY || baseZ >= maxZ ||
                double.IsInfinity(minX) || double.IsInfinity(maxX) || double.IsInfinity(minY)
                || double.IsInfinity(maxY) || double.IsInfinity(maxZ))
                return null;

            var mesh = new MeshBuilder(true, false);
            mesh.AddBox(new Point3D(cx, cy, baseZ + z / 2), x, y, z);
            return mesh.ToMesh(freeze: true);
        }
    }
}
