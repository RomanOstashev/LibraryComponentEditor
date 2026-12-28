using System;
using System.Windows;
using System.Windows.Media;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private (Guid? Basis, string Port) _hoveredGuide;
        private Brush _selectedGuideBrush;

        private Brush GetSelectedGuideBrush()
        {
            if (_selectedGuideBrush == null)
            {
                var brush = new SolidColorBrush(SelectedEdges.Color);
                brush.Freeze();
                _selectedGuideBrush = brush;
            }
            return _selectedGuideBrush;
        }

        private (Guid? Basis, string Port) HitSceneGuide(Point point)
        {
            (Guid? Basis, string Port) hit = default;
            double distance = ProjectedGuideMarker.HitRadius * ProjectedGuideMarker.HitRadius;
            bool hitSelected = false;
            foreach (var entry in _portGuides)
                Consider(null, entry.Key, entry.Value.DistanceSquared(point), _selectedPorts.Contains(entry.Key));
            foreach (var entry in _basisGuides)
                Consider(entry.Key, null, entry.Value.DistanceSquared(point), _selectedBases.Contains(entry.Key));
            return hit;

            void Consider(Guid? basis, string port, double candidate, bool selected)
            {
                // Pick the nearest guide; on coincident guides prefer a selected
                // one, otherwise retain the first (ports also draw on top).
                if (candidate < distance || candidate == distance &&
                    ((!hit.Basis.HasValue && hit.Port == null) || selected && !hitSelected))
                {
                    distance = candidate;
                    hit = (basis, port);
                    hitSelected = selected;
                }
            }
        }

        private void ShowGuideHover((Guid? Basis, string Port) guide)
        {
            _hoveredGuide = guide;
            var name = guide.Basis.HasValue ? _basisGuides[guide.Basis.Value].Name : guide.Port;
            if (!Equals(Viewport.ToolTip, name))
                Viewport.ToolTip = name;
        }

        private void ClearGuideHover() => ShowGuideHover(default);

        private void ClearUnavailableGuideHover()
        {
            if (_hoveredGuide.Basis.HasValue && !_basisGuides.ContainsKey(_hoveredGuide.Basis.Value) ||
                _hoveredGuide.Port != null && !_portGuides.ContainsKey(_hoveredGuide.Port))
                ClearGuideHover();
        }
    }
}
