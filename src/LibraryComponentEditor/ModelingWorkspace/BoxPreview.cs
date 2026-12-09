using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal static class BoxPreview
    {
        internal static ConstructionDraft CreateDraft(string sourceText, Guid? targetId = null, double[] initial = null)
        {
            var values = initial ?? new double[] { 800, 300, 500, 0, 0, 0 };
            return new ConstructionDraft(targetId.HasValue ? "Редактировать построение" : "Пробное тело",
                sourceText, targetId, numbers => Build(numbers, draft: true),
                new DraftField("Размер X, мм", values[0], true), new DraftField("Размер Y, мм", values[1], true),
                new DraftField("Размер Z, мм", values[2], true), new DraftField("X основания, мм", values[3], false),
                new DraftField("Y основания, мм", values[4], false), new DraftField("Z основания, мм", values[5], false));
        }

        internal static GeometryModel3D Build(double[] values, bool draft)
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

            var mesh = new MeshBuilder(false, false);
            mesh.AddBox(new Point3D(cx, cy, baseZ + z / 2), x, y, z);
            var material = new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(draft ? (byte)115 : (byte)255, 69, 156, 222)));
            var model = new GeometryModel3D(mesh.ToMesh(), material);
            model.Freeze();
            return model;
        }
    }
}
