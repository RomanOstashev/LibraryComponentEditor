using System;
using System.Collections.Generic;
using System.Globalization;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ModelingWorkspace;

namespace LceBooleanPrototype
{
    internal sealed class ProbeCase
    {
        internal string Name { get; set; }
        internal NativeBooleanMesh A { get; set; }
        internal NativeBooleanMesh B { get; set; }
        internal int Operation { get; set; }
        internal bool Repair { get; set; } = true;
        internal int ExpectedStatus { get; set; }
        internal double ExpectedVolume { get; set; }
        internal (double X, double Y, double Z)? ExpectedBounds { get; set; }
        internal bool CheckCorruptCopies { get; set; }
        internal string Lua { get; set; }
        internal string Notes { get; set; }

        internal bool Matches(NativeBooleanInfo info)
        {
            if (info.Status != ExpectedStatus) return false;
            if (info.Status == 1) return info.InputA == 0 && info.InputB == 0 && info.Result == 0 && info.Volume == 0;
            if (info.Status == 2) return Repair ? info.InputA != 0 && info.InputB == 0 :
                info.RawA == 2 && info.RawB == 2 && info.InputA == 2 && info.InputB == 2;
            return info.Result == 0 && info.InputA == 0 && info.InputB == 0 && info.Triangles > 0 &&
                Math.Abs(info.Volume - ExpectedVolume) <= Math.Max(0.001, ExpectedVolume * 1e-6) &&
                ExpectedBounds.HasValue && Math.Abs(info.SizeX - ExpectedBounds.Value.X) < 1e-6 &&
                Math.Abs(info.SizeY - ExpectedBounds.Value.Y) < 1e-6 && Math.Abs(info.SizeZ - ExpectedBounds.Value.Z) < 1e-6;
        }
    }

    internal static class ProbeCases
    {
        private const int Subtract = 0, Unite = 1, Intersect = 2;
        private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        private static NativeBooleanMesh Body(double x, double y, double z, double dx = 0, double dz = 0, double angle = 0, bool invalid = false)
        {
            var recipe = new SolidRecipe(LuaPrimitiveSignatures.BlockOperation, new[] { x, y, z, dx, 0, dz },
                angle == 0 ? Array.Empty<(string, double[])>() : new[] { (LuaPrimitiveSignatures.RotateOperation, new[] { 0d, 0, 0, 0, 0, 1, angle }) });
            var preview = PrimitivePreview.FromRecipe(recipe);
            return new NativeBooleanMesh(preview.Topology, preview.SurfaceIds, invalid);
        }
        private static NativeBooleanMesh Cylinder(double radius, double height, double z)
        {
            var preview = PrimitivePreview.Build(LuaPrimitiveSignatures.CylinderOperation, new[] { radius, height, 0d, 0, z });
            return new NativeBooleanMesh(preview.Topology, preview.SurfaceIds);
        }
        private static string LuaBlock(double x, double y, double z, double dx = 0, double dz = 0, double angle = 0)
        {
            string value = $"CreateBlock({N(x)}, {N(y)}, {N(z)}, Placement3D(Point3D({N(dx)}, 0, {N(dz)}), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))";
            return angle == 0 ? value : value + $":Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 0, 1)), math.rad({N(angle)}))";
        }
        private static string LuaCylinder(double radius, double height, double z) =>
            $"CreateRightCircularCylinder({N(radius)}, {N(height)}, Placement3D(Point3D(0, 0, {N(z)}), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))";
        private static ProbeCase Cubes(string name, double offset, int op, int status, double volume, double? x, bool repair = true, bool invalid = false, bool checkCorruptCopies = false) =>
            new ProbeCase { Name = name, A = Body(100, 100, 100, invalid: invalid), B = Body(100, 100, 100, offset),
                Operation = op, Repair = repair, ExpectedStatus = status, ExpectedVolume = volume, ExpectedBounds = x.HasValue ? ((double, double, double)?)(x.Value, 100, 100) : null, CheckCorruptCopies = checkCorruptCopies,
                Lua = repair && !invalid ? Script(LuaBlock(100, 100, 100), LuaBlock(100, 100, 100, offset), op) : null };
        private static string Script(string a, string b, int operation) =>
            "-- LCE: RengaObjectType=Equipment\nlocal a = " + a + "\nlocal b = " + b + "\nlocal result = " +
            new[] { "Subtract", "Unite", "Intersect" }[operation] + "(a, b)\nlocal geometry = ModelGeometry()\ngeometry:AddSolid(result)\nStyle.SetDetailedGeometry(geometry)\n";
        internal static IEnumerable<ProbeCase> Create()
        {
            yield return Cubes("01-raw-render-seams", 40, Intersect, 2, 0, null, repair: false);
            yield return Cubes("02-overlap", 40, Intersect, 0, 600000, 60, checkCorruptCopies: true);
            yield return Cubes("03-union", 40, Unite, 0, 1400000, 140);
            yield return Cubes("04-subtract", 40, Subtract, 0, 400000, 40);
            yield return Cubes("05-contact", 100, Intersect, 1, 0, null);
            yield return Cubes("06-separated", 120, Intersect, 1, 0, null);
            yield return Cubes("07-invalid-hole", 40, Intersect, 2, 0, null, invalid: true);
            foreach (int side in new[] { 100, 120 })
            {
                double radius = side == 100 ? 20 : 25;
                double area = 64 * radius * radius * Math.Sin(2 * Math.PI / 64) / 2;
                yield return new ProbeCase { Name = $"08-cylinder-{side}", A = Body(side, side, side), B = Cylinder(radius, side + 20, -10),
                    Operation = Subtract, ExpectedVolume = side * side * side - area * side, ExpectedBounds = (side, side, side),
                    Notes = $"64-segment cylinder; analytic CAD volume {N(side * side * side - Math.PI * radius * radius * side)} mm³",
                    Lua = Script(LuaBlock(side, side, side), LuaCylinder(radius, side + 20, -10), Subtract) };
                double width = side == 100 ? 20 : 30, depth = side == 100 ? 40 : 50;
                yield return new ProbeCase { Name = $"09-rotated-prism-{side}", A = Body(side, side, side), B = Body(width, depth, side + 20, dz: -10, angle: 30),
                    Operation = Subtract, ExpectedVolume = side * side * side - width * depth * side, ExpectedBounds = (side, side, side),
                    Lua = Script(LuaBlock(side, side, side), LuaBlock(width, depth, side + 20, dz: -10, angle: 30), Subtract) };
            }
        }
    }
}
