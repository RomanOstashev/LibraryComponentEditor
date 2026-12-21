using System;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionValues
    {
        internal double[] GetPortPlacement(LuaConstruction placement, out string error)
        {
            var args = placement.Numbers.Select(Resolve).ToArray();
            error = args.Select(a => a.Error).FirstOrDefault(e => e != null);
            if (error != null)
                return null;
            if (args.Any(a => !a.Value.HasValue || !NumericValue.IsFinite(a.Value.Value))
                || args.Take(3).Any(a => a.Unit != Unit.Number && a.Unit != Unit.Millimeters)
                || args.Skip(3).Any(a => a.Unit != Unit.Number))
            {
                error = "Координаты задаются в миллиметрах, направления осей — числами без единиц.";
                return null;
            }

            var values = args.Select(a => a.Value.Value).ToArray();
            var z = UnitVector(values, 3);
            var x = UnitVector(values, 6);
            if (z == null || x == null
                || Math.Abs(z[0] * x[0] + z[1] * x[1] + z[2] * x[2]) > 1e-8)
            {
                error = "Задайте два ненулевых взаимно перпендикулярных направления Z и X.";
                return null;
            }
            Array.Copy(z, 0, values, 3, 3);
            Array.Copy(x, 0, values, 6, 3);
            return values;
        }

        private static double[] UnitVector(double[] values, int start)
        {
            var vector = values.Skip(start).Take(3).ToArray();
            double scale = vector.Max(n => Math.Abs(n));
            if (scale == 0)
                return null;
            for (int i = 0; i < vector.Length; i++)
                vector[i] /= scale;
            double length = Math.Sqrt(vector.Sum(n => n * n));
            return vector.Select(n => n / length).ToArray();
        }
    }
}
