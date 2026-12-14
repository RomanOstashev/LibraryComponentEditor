using System;
using System.Linq;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal static class BoxPreview
    {
        private static readonly string[] FieldNames =
            { "Размер X", "Размер Y", "Размер Z", "X основания", "Y основания", "Z основания" };

        private static readonly double[] Defaults = { 100, 100, 100, 0, 0, 0 };

        internal static ConstructionDraft CreateDraft(string sourceText, Guid? targetId = null, double[] initial = null,
            bool[] readOnly = null, bool[] bindable = null, StyleParameterOption[] boundParameters = null, string[] formulas = null)
        {
            var values = initial ?? Defaults;
            var fields = FieldNames.Select((name, i) =>
                new DraftField(name, values[i], Defaults[i], i < 3, readOnly?[i] == true, bindable?[i] != false, boundParameters?[i], formulas?[i])).ToArray();
            return new ConstructionDraft(sourceText, targetId, Build, fields);
        }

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
