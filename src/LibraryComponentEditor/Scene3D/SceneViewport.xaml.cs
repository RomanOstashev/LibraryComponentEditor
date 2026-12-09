using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport : UserControl
    {
        internal void ShowDraft(GeometryModel3D preview) => DraftGeometry.Content = preview;

        internal void ShowAccepted(IEnumerable<GeometryModel3D> solids)
        {
            var group = new Model3DGroup();
            foreach (var solid in solids)
                if (solid != null)
                    group.Children.Add(solid);

            group.Freeze();
            AcceptedGeometry.Content = group;
        }

        public SceneViewport()
        {
            InitializeComponent();

            GridLines.SetLineColor((Color)FindResource("SceneGridColor"));
            GridLines.Refresh(Viewport.Camera);
            Viewport.CameraChanged += (sender, args) => GridLines.Refresh(Viewport.Camera);
        }
    }
}
