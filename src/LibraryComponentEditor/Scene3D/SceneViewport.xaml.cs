using System.Windows.Controls;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport : UserControl
    {
        private const int GridHalfSize = 2500;
        private const int MinorSpacing = 100;
        private const int MajorSpacing = 1000;

        public SceneViewport()
        {
            InitializeComponent();

            var minorPoints = new Point3DCollection();
            var majorPoints = new Point3DCollection();
            for (int coordinate = -GridHalfSize; coordinate <= GridHalfSize; coordinate += MinorSpacing)
            {
                var points = coordinate % MajorSpacing == 0 ? majorPoints : minorPoints;
                points.Add(new Point3D(coordinate, -GridHalfSize, 0));
                points.Add(new Point3D(coordinate, GridHalfSize, 0));
                points.Add(new Point3D(-GridHalfSize, coordinate, 0));
                points.Add(new Point3D(GridHalfSize, coordinate, 0));
            }

            minorPoints.Freeze();
            majorPoints.Freeze();
            MinorGrid.Points = minorPoints;
            MajorGrid.Points = majorPoints;
        }
    }
}
