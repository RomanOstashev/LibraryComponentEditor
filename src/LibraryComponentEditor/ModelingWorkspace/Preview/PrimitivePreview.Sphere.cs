using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed partial class PrimitivePreview
    {
        private static PrimitivePreview BuildSphere(Point3D center, double radius)
        {
            // A sphere is centered, unlike the base point of a block or cylinder.
            foreach (double coordinate in new[] { center.X, center.Y, center.Z })
            {
                double min = coordinate - radius, max = coordinate + radius;
                if (min >= max || double.IsInfinity(min) || double.IsInfinity(max) || double.IsInfinity(max - min))
                    return null;
            }

            // Closed indexed mesh: a single vertex per pole, no seam duplicates and
            // consistently outward triangles. Smooth radial normals for rendering.
            // 64 meridian segments match the existing cylinder tessellation.
            const int around = 64, latitude = 32;
            var mesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection(),
                Normals = new Vector3DCollection(),
                TriangleIndices = new Int32Collection()
            };
            AddVertex(new Vector3D(0, 0, 1));
            for (int ring = 1; ring < latitude; ring++)
            {
                double theta = Math.PI * ring / latitude;
                for (int j = 0; j < around; j++)
                {
                    double phi = 2 * Math.PI * j / around;
                    AddVertex(new Vector3D(Math.Sin(theta) * Math.Cos(phi),
                        Math.Sin(theta) * Math.Sin(phi), Math.Cos(theta)));
                }
            }
            int south = mesh.Positions.Count;
            AddVertex(new Vector3D(0, 0, -1));
            for (int j = 0; j < around; j++)
            {
                int next = (j + 1) % around;
                Triangle(0, Index(1, j), Index(1, next));
                for (int ring = 1; ring < latitude - 1; ring++)
                {
                    int a = Index(ring, j), b = Index(ring + 1, j);
                    int c = Index(ring + 1, next), d = Index(ring, next);
                    Triangle(a, b, c);
                    Triangle(a, c, d);
                }
                Triangle(Index(latitude - 1, j), south, Index(latitude - 1, next));
            }
            mesh.Freeze();

            // Three great circles are selection guides only. The regular scene
            // shows a smooth sphere without invented edges.
            var selection = new Point3DCollection();
            for (int axis = 0; axis < 3; axis++)
                for (int j = 0; j < around; j++)
                {
                    selection.Add(CirclePoint(axis, j));
                    selection.Add(CirclePoint(axis, (j + 1) % around));
                }
            return new PrimitivePreview(mesh, new Point3DCollection(), selectionEdges: selection,
                surfaceIds: Enumerable.Repeat(1, mesh.TriangleIndices.Count / 3).ToArray());

            int Index(int ring, int j) => 1 + (ring - 1) * around + j;
            void AddVertex(Vector3D normal)
            {
                mesh.Positions.Add(center + radius * normal);
                mesh.Normals.Add(normal);
            }
            void Triangle(int a, int b, int c)
            {
                mesh.TriangleIndices.Add(a);
                mesh.TriangleIndices.Add(b);
                mesh.TriangleIndices.Add(c);
            }
            Point3D CirclePoint(int axis, int j)
            {
                double angle = 2 * Math.PI * j / around;
                double x = radius * Math.Cos(angle), y = radius * Math.Sin(angle);
                return center + (axis == 0 ? new Vector3D(0, x, y)
                    : axis == 1 ? new Vector3D(x, 0, y) : new Vector3D(x, y, 0));
            }
        }
    }
}
