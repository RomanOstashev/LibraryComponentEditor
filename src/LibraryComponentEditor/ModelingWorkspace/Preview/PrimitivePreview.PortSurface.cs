using System;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed partial class PrimitivePreview
    {
        internal static (Point3D Origin, Vector3D Normal)? PortSurfaceAt(SolidRecipe shape, Point3D point, bool snap)
        {
            if (shape == null || LuaPrimitiveSignatures.IsBoolean(shape.Operation) || !TryRecipeMatrix(shape, out var world) ||
                !TryInvertLinear(world, out var inverse))
                return null;
            var relative = point - new Point3D(world.OffsetX, world.OffsetY, world.OffsetZ);
            var hit = (Point3D)inverse.Transform(relative);
            if (!NumericValue.IsFinite(hit.X) || !NumericValue.IsFinite(hit.Y) || !NumericValue.IsFinite(hit.Z))
                return null;
            var v = PrimitiveLocalValues(shape);
            bool cylinder = LuaPrimitiveSignatures.IsCylinder(shape.Operation);
            bool cone = shape.Operation == LuaPrimitiveSignatures.ConeOperation;
            if (shape.Operation == LuaPrimitiveSignatures.PrismOperation)
            {
                return TransformPortSurface(PrismPortSurface(v, hit, snap), world, inverse, point, snap);
            }
            int n = LuaPrimitiveSignatures.Dimensions(shape.Operation).Count;
            if (n == 0 || v.Length != n + 3)
                return null;
            var origin = new Point3D(v[n], v[n + 1], v[n + 2]);
            if (LuaPrimitiveSignatures.UsesCenterPoint(shape.Operation))
            {
                var radial = hit - origin;
                if (radial.LengthSquared == 0)
                    return null;
                radial = TransformNormal(radial, inverse);
                if (radial.LengthSquared == 0)
                    return null;
                // No planar face exists: Shift keeps the clicked surface point.
                return (point, radial);
            }
            double height = v[n - 1];
            double epsilon = Math.Max(1e-6, v.Take(n).Min() * 1e-6);
            if (shape.Operation == LuaPrimitiveSignatures.PyramidOperation)
            {
                return TransformPortSurface(PyramidPortSurface(origin, v[0] / 2, v[1] / 2, height, hit, epsilon, snap),
                    world, inverse, point, snap);
            }
            if (cone)
            {
                epsilon = Math.Min(epsilon, Math.Min(v[0], height) * 0.001);
                // Local dimensions require a local tolerance. Also compare the
                // exact rendered apex to guard against inverse-matrix noise
                // after arbitrary rotations and allocation of a far origin.
                var apex = ConeApex(origin, height);
                if (point == world.Transform(apex) || ((hit - apex) / epsilon).Length <= 1)
                    return null;
            }
            bool Near(double a, double b) => Math.Abs(a - b) <= epsilon;

            Vector3D normal;
            var center = hit;
            if (Near(hit.Z, origin.Z) || !cone && Near(hit.Z, origin.Z + height))
            {
                normal = new Vector3D(0, 0, Near(hit.Z, origin.Z) ? -1 : 1);
                center = new Point3D(origin.X, origin.Y, normal.Z > 0 ? origin.Z + height : origin.Z);
            }
            else if (cone)
            {
                var radial = new Vector3D(hit.X - origin.X, hit.Y - origin.Y, 0);
                if (radial.LengthSquared == 0)
                    return null; // No unique normal at the apex.
                radial.Normalize();
                normal = ConeSideNormal(radial, v[0], height);
                // The sloped side has no planar face center; retain the hit point.
            }
            else if (cylinder)
            {
                normal = new Vector3D(hit.X - origin.X, hit.Y - origin.Y, 0);
                if (normal.LengthSquared <= epsilon * epsilon)
                    return null;
                if (shape.Operation == LuaPrimitiveSignatures.EllipticalCylinderOperation && v[0] != v[1])
                {
                    double scale = Math.Min(v[0], v[1]);
                    normal = new Vector3D(normal.X / v[0] * (scale / v[0]),
                        normal.Y / v[1] * (scale / v[1]), 0);
                }
                // The curved wall has no planar face center; keep the cursor position.
            }
            else if (Near(hit.X, origin.X - v[0] / 2) || Near(hit.X, origin.X + v[0] / 2))
            {
                normal = new Vector3D(Math.Sign(hit.X - origin.X), 0, 0);
                center = new Point3D(origin.X + normal.X * v[0] / 2, origin.Y, origin.Z + height / 2);
            }
            else if (Near(hit.Y, origin.Y - v[1] / 2) || Near(hit.Y, origin.Y + v[1] / 2))
            {
                normal = new Vector3D(0, Math.Sign(hit.Y - origin.Y), 0);
                center = new Point3D(origin.X, origin.Y + normal.Y * v[1] / 2, origin.Z + height / 2);
            }
            else return null;
            normal = TransformNormal(normal, inverse);
            if (normal.LengthSquared == 0)
                return null;
            return (snap ? world.Transform(center) : point, normal);
        }

        private static (Point3D Origin, Vector3D Normal)? TransformPortSurface(
            (Point3D Origin, Vector3D Normal)? surface, Matrix3D world, Matrix3D inverse, Point3D point, bool snap)
        {
            if (!surface.HasValue)
                return null;
            var normal = TransformNormal(surface.Value.Normal, inverse);
            if (normal.LengthSquared == 0)
                return null;
            return (snap ? world.Transform(surface.Value.Origin) : point, normal);
        }
    }
}
