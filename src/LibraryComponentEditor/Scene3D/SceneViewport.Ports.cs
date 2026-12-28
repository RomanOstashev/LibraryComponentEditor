using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.Scene3D
{
    public partial class SceneViewport
    {
        private readonly Dictionary<string, PortGuide> _portGuides = new Dictionary<string, PortGuide>(StringComparer.Ordinal);
        private PortGuide _draftPortGuide;
        private PortGuide _portGhost;
        private readonly HashSet<string> _selectedPorts = new HashSet<string>(StringComparer.Ordinal);

        internal event Action<string> PortSelectionRequested;

        internal void ShowPortMarkers(IEnumerable<(string Name, double[] Values)> placements, IEnumerable<string> selected, Point3D? draftOrigin)
        {
            var valid = placements.Where(port => port.Values?.Length >= 6).ToArray();
            var names = new HashSet<string>(valid.Select(port => port.Name), StringComparer.Ordinal);
            foreach (var name in _portGuides.Keys.Where(name => !names.Contains(name)).ToArray())
            {
                _portGuides[name].RemoveFrom(PortMarkersOverlay);
                _portGuides.Remove(name);
            }

            ClearUnavailableGuideHover();
            _selectedPorts.Clear();
            _selectedPorts.UnionWith(selected);
            foreach (var (name, values) in valid)
            {
                if (!_portGuides.TryGetValue(name, out var guide))
                {
                    guide = new PortGuide(PortMarkersOverlay);
                    _portGuides.Add(name, guide);
                }
                bool isSelected = _selectedPorts.Contains(name);
                guide.SetPlacement(new Point3D(values[0], values[1], values[2]),
                    new Vector3D(values[3], values[4], values[5]),
                    isSelected ? GetSelectedGuideBrush() : Brushes.DeepSkyBlue, isSelected ? 1 : 0);
            }

            if (draftOrigin.HasValue && _draftPortGuide == null)
                _draftPortGuide = new PortGuide(PortMarkersOverlay);
            _draftPortGuide?.SetPlacement(draftOrigin, null, GetSelectedGuideBrush(), 2);
            RefreshGuides();
        }

        internal void ShowPortGhost(Point3D? origin, Vector3D? axis)
        {
            if (origin.HasValue && _portGhost == null)
                _portGhost = new PortGuide(PortMarkersOverlay, opacity: 0.55);
            if (_portGhost == null)
                return;
            _portGhost.SetPlacement(origin, axis, GetSelectedGuideBrush(), 3);
            _portGhost.Refresh(GetGuideProjection());
        }

        private void RefreshPortGuide(ViewportProjection projection)
        {
            foreach (var guide in _portGuides.Values)
                guide.Refresh(projection);
            _draftPortGuide?.Refresh(projection);
            _portGhost?.Refresh(projection);
        }
    }
}
