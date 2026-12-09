using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport : UserControl
    {
        internal void ShowDraft(GeometryModel3D preview) => DraftGeometry.Content = preview;

        public SceneViewport()
        {
            InitializeComponent();

            GridLines.SetLineColor((Color)FindResource("SceneGridColor"));
            GridLines.Refresh(Viewport.Camera);
            Viewport.CameraChanged += (sender, args) => GridLines.Refresh(Viewport.Camera);
        }
    }
}
