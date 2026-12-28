using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed partial class PrimitivePreview
    {
        private static PrimitivePreview BuildCone(Point3D origin, double radius, double height)
        {
            const int segments = 64;
            var apex = ConeApex(origin, height);
            // Closed indexed topology with one vertex per rim position, base center
            // and apex. Render normals split the base from the smooth side.
            var topology = new MeshGeometry3D
            {
                Positions = new Point3DCollection(),
                TriangleIndices = new Int32Collection()
            };
            var mesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection(),
                Normals = new Vector3DCollection(),
                TriangleIndices = new Int32Collection()
            };
            for (int i = 0; i < segments; i++)
            {
                var radial = Radial(i);
                var point = origin + radius * radial;
                topology.Positions.Add(point);
                AddRenderVertex(point, ConeSideNormal(radial, radius, height));
            }
            for (int i = 0; i < segments; i++)
                AddRenderVertex(topology.Positions[i], new Vector3D(0, 0, -1));
            int baseCenter = segments, tip = segments + 1;
            topology.Positions.Add(origin);
            topology.Positions.Add(apex);
            int renderCenter = mesh.Positions.Count;
            AddRenderVertex(origin, new Vector3D(0, 0, -1));
            var rim = new Point3DCollection();
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                int renderTip = mesh.Positions.Count;
                AddRenderVertex(apex, ConeSideNormal(Radial(i + 0.5), radius, height));
                Triangle(topology.TriangleIndices, i, next, tip);
                Triangle(topology.TriangleIndices, baseCenter, next, i);
                Triangle(mesh.TriangleIndices, i, next, renderTip);
                Triangle(mesh.TriangleIndices, renderCenter, segments + next, segments + i);
                rim.Add(topology.Positions[i]);
                rim.Add(topology.Positions[next]);
            }
            topology.Freeze();
            mesh.Freeze();

            var selection = rim.Clone();
            // The cone has no sharp longitudinal edges. The meridians help
            // locate its apex during selection, not when it is unselected.
            for (int i = 0; i < segments; i += segments / 4)
            {
                selection.Add(topology.Positions[i]);
                selection.Add(apex);
            }
            return new PrimitivePreview(mesh, rim, topology, selection,
                Enumerable.Range(0, topology.TriangleIndices.Count / 3).Select(i => i % 2 == 0 ? 1 : 0).ToArray());

            Vector3D Radial(double i)
            {
                double angle = i * (2 * Math.PI / segments);
                return new Vector3D(Math.Cos(angle), Math.Sin(angle), 0);
            }
            void AddRenderVertex(Point3D point, Vector3D normal)
            {
                mesh.Positions.Add(point);
                mesh.Normals.Add(normal);
            }
            void Triangle(Int32Collection indices, int a, int b, int c)
            {
                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
            }
        }

        private static Point3D ConeApex(Point3D origin, double height) =>
            origin + new Vector3D(0, 0, height);

        private static Vector3D ConeSideNormal(Vector3D radial, double radius, double height)
        {
            double scale = Math.Max(radius, height);
            var normal = radial * (height / scale) + new Vector3D(0, 0, radius / scale);
            normal.Normalize();
            return normal;
        }
    }
}
