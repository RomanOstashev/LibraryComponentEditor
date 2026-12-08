using System.Windows.Controls;
using System.Windows.Media;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport : UserControl
    {
        public SceneViewport()
        {
            InitializeComponent();

            GridLines.SetLineColor((Color)FindResource("SceneGridColor"));
            GridLines.Refresh(Viewport.Camera);
            Viewport.CameraChanged += (sender, args) => GridLines.Refresh(Viewport.Camera);
        }
    }
}
