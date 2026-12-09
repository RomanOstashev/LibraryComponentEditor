using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal static class BoxPreview
    {
        internal static ConstructionDraft CreateDraft()
        {
            return new ConstructionDraft("Пробное тело", Build,
                new DraftField("Размер X, мм", 800, true), new DraftField("Размер Y, мм", 300, true),
                new DraftField("Размер Z, мм", 500, true), new DraftField("X основания, мм", 0, false),
                new DraftField("Y основания, мм", 0, false), new DraftField("Z основания, мм", 0, false));
        }

        private static GeometryModel3D Build(double[] values)
        {
            double x = values[0], y = values[1], z = values[2];
            double cx = values[3], cy = values[4], baseZ = values[5];
            double minX = cx - x / 2, maxX = cx + x / 2;
            double minY = cy - y / 2, maxY = cy + y / 2;
            double maxZ = baseZ + z;
            if (minX >= maxX || minY >= maxY || baseZ >= maxZ ||
                double.IsInfinity(minX) || double.IsInfinity(maxX) || double.IsInfinity(minY)
                || double.IsInfinity(maxY) || double.IsInfinity(maxZ))
                return null;

            var mesh = new MeshBuilder(false, false);
            mesh.AddBox(new Point3D(cx, cy, baseZ + z / 2), x, y, z);
            var material = new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(115, 69, 156, 222)));
            var model = new GeometryModel3D(mesh.ToMesh(), material);
            model.Freeze();
            return model;
        }
    }
}
