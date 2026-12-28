using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed partial class PrimitivePreview
    {
        internal PrimitivePreview(MeshGeometry3D mesh, Point3DCollection edges, MeshGeometry3D topology = null,
            Point3DCollection selectionEdges = null, int[] surfaceIds = null, IReadOnlyList<TangentSeam> tangentSeams = null,
            bool showTangentEdges = true)
        {
            Mesh = mesh;
            Topology = topology ?? mesh;
            SurfaceIds = surfaceIds ?? Array.Empty<int>();
            SharpEdges = edges;
            SharpEdges.Freeze();
            BaseSelectionEdges = selectionEdges ?? edges;
            BaseSelectionEdges.Freeze();
            TangentSeams = tangentSeams ?? Array.Empty<TangentSeam>();
            DefaultTangentVisibility = showTangentEdges;
            Edges = VisibleEdges(SharpEdges);
            SelectionEdges = ReferenceEquals(SharpEdges, BaseSelectionEdges) ? Edges : VisibleEdges(BaseSelectionEdges);
        }

        private Point3DCollection VisibleEdges(Point3DCollection edges)
        {
            if (!TangentSeams.Any(seam => seam.Visible))
                return edges;
            var combined = new Point3DCollection(edges.Concat(TangentSeams.Where(seam => seam.Visible).SelectMany(seam => seam.Points)));
            combined.Freeze();
            return combined;
        }

        internal PrimitivePreview WithTangentVisibility(bool show)
        {
            if (DefaultTangentVisibility == show && TangentSeams.All(seam => seam.Visible == show))
                return this;
            var seams = TangentSeams.GroupBy(seam => seam.Surfaces).Select(group =>
                group.Count() == 1 ? group.First().WithVisibility(show)
                : new TangentSeam(group.Key, new Point3DCollection(group.SelectMany(seam => seam.Points)), show)).ToArray();
            return new PrimitivePreview(Mesh, SharpEdges, Topology, BaseSelectionEdges, SurfaceIds, seams, show);
        }

        // A valid empty volume is not a failure (null). Freeze so it is safe across WPF dispatchers.
        internal static PrimitivePreview Empty { get; } = CreateEmpty();
        internal bool IsEmpty => Mesh.Positions.Count == 0;
        private static PrimitivePreview CreateEmpty()
        {
            var mesh = new MeshGeometry3D();
            mesh.Freeze();
            return new PrimitivePreview(mesh, new Point3DCollection());
        }

        internal MeshGeometry3D Mesh { get; }
        // Keep kernel topology intact across chained Booleans; render-only normal splits must not require welding again.
        internal MeshGeometry3D Topology { get; }
        // A stable source surface label per topology triangle survives native Boolean remeshing.
        // Even identifiers are planar; odd identifiers are curved. Within an operand, distinct
        // identifiers describe distinct source surface patches (not tessellation triangles).
        internal int[] SurfaceIds { get; }
        internal Point3DCollection SharpEdges { get; }
        internal Point3DCollection BaseSelectionEdges { get; }
        internal IReadOnlyList<TangentSeam> TangentSeams { get; }
        internal bool DefaultTangentVisibility { get; }
        // Mixed results toggle to hidden; all-hidden results toggle to visible.
        // On a body with no identifiable seams retain explicit/default flag behavior.
        internal bool ShowTangentEdges => TangentSeams.Count == 0 ? DefaultTangentVisibility
            : TangentSeams.Any(seam => seam.Visible);
        internal Point3DCollection Edges { get; }
        // Smooth bodies can have a selection guide without introducing visible construction edges.
        internal Point3DCollection SelectionEdges { get; }

        internal static PrimitivePreview FromRecipe(SolidRecipe shape, string extraOperation = null, double[] extraValues = null)
        {
            return Evaluate(shape, new Dictionary<SolidRecipe, PrimitivePreview>(), extraOperation, extraValues);
        }

        private static PrimitivePreview Evaluate(SolidRecipe shape, Dictionary<SolidRecipe, PrimitivePreview> cache,
            string extraOperation = null, double[] extraValues = null)
        {
            if (shape == null)
                return null;
            if (extraOperation == null && cache.TryGetValue(shape, out var cached))
                return cached;
            if (shape.Placement != null && !PlacementBasis.PreservesPrimitive(shape.Operation, shape.Values, shape.Placement))
                return null;
            var preview = LuaPrimitiveSignatures.IsBoolean(shape.Operation)
                ? BooleanPreview.Calculate(shape.Operation, shape.Operands.Select(operand => Evaluate(operand, cache)).ToArray()).Preview
                : Build(shape.Operation, PrimitiveLocalValues(shape));
            preview = TransformPreview(preview, shape, extraOperation, extraValues);
            bool? explicitVisibility = extraOperation == LuaPrimitiveSignatures.TangentEdgesOperation
                ? (bool?)(extraValues[0] != 0) : shape.ExplicitTangentVisibility;
            if (preview != null && explicitVisibility.HasValue)
                preview = preview.WithTangentVisibility(explicitVisibility.Value);
            if (extraOperation == null)
                cache[shape] = preview;
            return preview;
        }

        private static double[] PrimitiveLocalValues(SolidRecipe shape)
        {
            if (shape.Placement == null)
                return shape.Values;
            var values = (double[])shape.Values.Clone();
            Array.Clear(values, values.Length - 3, 3);
            return values;
        }

        internal static PrimitivePreview Build(string operation, double[] values)
        {
            if (operation == LuaPrimitiveSignatures.PrismOperation)
                return PrismPolygon.TryCreate(values, out var polygon, out _) ? BuildPrism(polygon, values) : null;

            int dimensions = LuaPrimitiveSignatures.Dimensions(operation).Count;
            if (!LuaPrimitiveSignatures.HasEditablePlacement(operation) || values.Length != dimensions + 3
                || !values.All(NumericValue.IsFinite)
                || values.Take(dimensions).Any(value => value <= 0))
                return null;

            var origin = new Point3D(values[dimensions], values[dimensions + 1], values[dimensions + 2]);
            if (LuaPrimitiveSignatures.UsesCenterPoint(operation))
                return BuildSphere(origin, values[0]);

            var (halfX, halfY) = LuaPrimitiveSignatures.BaseHalfExtents(operation, values);
            double height = values[dimensions - 1];
            double minX = origin.X - halfX, maxX = origin.X + halfX;
            double minY = origin.Y - halfY, maxY = origin.Y + halfY;
            double maxZ = origin.Z + height;
            if (minX >= maxX || minY >= maxY || origin.Z >= maxZ
                || double.IsInfinity(maxX - minX) || double.IsInfinity(maxY - minY) || double.IsInfinity(maxZ))
                return null;

            switch (operation)
            {
                case LuaPrimitiveSignatures.ConeOperation: return BuildCone(origin, halfX, height);
                case LuaPrimitiveSignatures.PyramidOperation: return BuildPyramid(origin, halfX, halfY, height);
                case LuaPrimitiveSignatures.CylinderOperation:
                case LuaPrimitiveSignatures.EllipticalCylinderOperation:
                    return BuildCylinder(origin, new Point3D(origin.X, origin.Y, maxZ), halfX, halfY);
                default: return BuildBox(origin, values[0], values[1], height);
            }
        }

        private static PrimitivePreview BuildCylinder(Point3D origin, Point3D top, double radiusX, double radiusY)
        {
            const int segments = 64;
            var builder = new MeshBuilder(true, false);
            MeshGeometry3D mesh;
            if (radiusX == radiusY)
            {
                // Equal semi-axes use exactly the existing circular cylinder path.
                builder.AddCylinder(origin, top, radiusX, segments, true, true);
                mesh = builder.ToMesh(freeze: true);
            }
            else
            {
                // A circular unit base scaled along local X/Y is the same closed
                // cylinder topology with an elliptical base and corrected normals.
                builder.AddCylinder(new Point3D(), new Point3D(0, 0, top.Z - origin.Z), 1, segments, true, true);
                mesh = builder.ToMesh(freeze: false);
                mesh.Positions = new Point3DCollection(mesh.Positions.Select(point =>
                    origin + new Vector3D(point.X * radiusX, point.Y * radiusY, point.Z)));
                double scale = Math.Min(radiusX, radiusY);
                mesh.Normals = new Vector3DCollection(mesh.Normals.Select(normal =>
                {
                    var transformed = new Vector3D(normal.X * (scale / radiusX), normal.Y * (scale / radiusY), normal.Z);
                    transformed.Normalize();
                    return transformed;
                }));
                mesh.Freeze();
            }
            var edges = new Point3DCollection();
            AddRim(edges, origin, radiusX, radiusY, segments);
            AddRim(edges, top, radiusX, radiusY, segments);
            // Both cylinder caps are planes; the entire side is one curved source surface.
            var surfaces = Enumerable.Range(0, mesh.TriangleIndices.Count / 3).Select(i =>
            {
                double z = mesh.Positions[mesh.TriangleIndices[i * 3]].Z;
                bool cap = z == mesh.Positions[mesh.TriangleIndices[i * 3 + 1]].Z
                    && z == mesh.Positions[mesh.TriangleIndices[i * 3 + 2]].Z;
                return cap ? (z == origin.Z ? 0 : 2) : 1;
            }).ToArray();
            return new PrimitivePreview(mesh, edges, surfaceIds: surfaces);
        }

        private static PrimitivePreview BuildBox(Point3D origin, double width, double depth, double height)
        {
            var mesh = new MeshBuilder(true, false);
            mesh.AddBox(new Point3D(origin.X, origin.Y, origin.Z + height / 2), width, depth, height);
            var geometry = mesh.ToMesh(freeze: true);
            var edges = new Point3DCollection();
            AddBoxEdges(edges, geometry.Bounds);
            var surfaces = Enumerable.Range(0, geometry.TriangleIndices.Count / 3).Select(i =>
            {
                var normal = geometry.Normals[geometry.TriangleIndices[3 * i]];
                return normal.X != 0 ? (normal.X > 0 ? 0 : 2)
                    : normal.Y != 0 ? (normal.Y > 0 ? 4 : 6) : (normal.Z > 0 ? 8 : 10);
            }).ToArray();
            return new PrimitivePreview(geometry, edges, surfaceIds: surfaces);
        }

        private static void AddRim(Point3DCollection edges, Point3D center, double radiusX, double radiusY, int segments)
        {
            var first = center + new Vector3D(radiusX, 0, 0);
            var previous = first;
            for (int i = 1; i < segments; i++)
            {
                double angle = i * (2 * Math.PI / segments);
                var next = center + new Vector3D(Math.Cos(angle) * radiusX, Math.Sin(angle) * radiusY, 0);
                edges.Add(previous);
                edges.Add(next);
                previous = next;
            }
            edges.Add(previous);
            edges.Add(first);
        }

        private static void AddBoxEdges(Point3DCollection edges, Rect3D bounds)
        {
            var corners = new Point3D[8];
            for (int i = 0; i < corners.Length; i++)
                corners[i] = new Point3D(bounds.X + ((i & 1) != 0 ? bounds.SizeX : 0),
                    bounds.Y + ((i & 2) != 0 ? bounds.SizeY : 0),
                    bounds.Z + ((i & 4) != 0 ? bounds.SizeZ : 0));

            for (int axis = 1; axis <= 4; axis <<= 1)
                for (int i = 0; i < corners.Length; i++)
                    if ((i & axis) == 0)
                    {
                        edges.Add(corners[i]);
                        edges.Add(corners[i | axis]);
                    }
        }
    }
}
