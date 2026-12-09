using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport : UserControl
    {
        private readonly DiffuseMaterial _solidMaterial;
        private readonly DiffuseMaterial _draftMaterial;

        public SceneViewport()
        {
            InitializeComponent();

            var solidColor = (Color)FindResource("SceneSolidColor");
            _solidMaterial = CreateMaterial(solidColor, 1);
            _draftMaterial = CreateMaterial(solidColor, 0.5);
            KeyLight.Direction = Viewport.DefaultCamera.LookDirection;

            GridLines.SetLineColor((Color)FindResource("SceneGridColor"));
            GridLines.Refresh(Viewport.Camera);
            Viewport.CameraChanged += (sender, args) => GridLines.Refresh(Viewport.Camera);
        }

        internal void ShowDraft(MeshGeometry3D preview)
        {
            var edges = new Point3DCollection();
            GeometryModel3D model = null;
            if (preview != null)
            {
                AddBoxEdges(edges, preview.Bounds);
                model = new GeometryModel3D(preview, _draftMaterial);
                model.Freeze();
            }
            edges.Freeze();
            DraftGeometry.Content = model;
            DraftEdges.Points = edges;
        }

        internal void ShowAccepted(IEnumerable<MeshGeometry3D> solids)
        {
            var group = new Model3DGroup();
            var edges = new Point3DCollection();
            foreach (var solid in solids)
            {
                if (solid == null)
                    continue;
                group.Children.Add(new GeometryModel3D(solid, _solidMaterial));
                AddBoxEdges(edges, solid.Bounds);
            }

            group.Freeze();
            edges.Freeze();
            AcceptedGeometry.Content = group;
            AcceptedEdges.Points = edges;
        }

        private static void AddBoxEdges(Point3DCollection edges, Rect3D bounds)
        {
            var corners = new Point3D[8];
            for (int i = 0; i < corners.Length; i++)
                corners[i] = new Point3D(bounds.X + ((i & 1) != 0 ? bounds.SizeX : 0),
                    bounds.Y + ((i & 2) != 0 ? bounds.SizeY : 0),
                    bounds.Z + ((i & 4) != 0 ? bounds.SizeZ : 0));

            // Adjacent corners differ by one coordinate. Emit each of the 12 edges once.
            for (int axis = 1; axis <= 4; axis <<= 1)
                for (int i = 0; i < corners.Length; i++)
                    if ((i & axis) == 0)
                    {
                        edges.Add(corners[i]);
                        edges.Add(corners[i | axis]);
                    }
        }

        private static DiffuseMaterial CreateMaterial(Color color, double opacity)
        {
            var material = new DiffuseMaterial(new SolidColorBrush(color) { Opacity = opacity });
            material.Freeze();
            return material;
        }
    }
}
