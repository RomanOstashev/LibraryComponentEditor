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
        private const double PortHitRadius = 9;
        private readonly Dictionary<string, PortGuide> _portGuides = new Dictionary<string, PortGuide>(StringComparer.Ordinal);
        private PortGuide _draftPortGuide;
        private PortGuide _portGhost;
        private string _selectedPort;
        private Brush _selectedPortBrush;
        private bool _showPortMarkers = true;
        private readonly Dictionary<string, string> _portNames = new Dictionary<string, string>(StringComparer.Ordinal);

        internal event Action<string> PortSelectionRequested;

        internal void ShowPortMarkers(IEnumerable<(string Name, double[] Values)> placements, string selected, Point3D? draftOrigin, IEnumerable<(string Name, string Label)> ports)
        {
            _portNames.Clear();
            foreach (var (name, label) in ports)
                _portNames[name] = string.IsNullOrWhiteSpace(label) || name == label ? name : $"{label} ({name})";
            ClearPortHover();
            var declaredPlacements = placements.ToArray();
            var valid = declaredPlacements.Where(port => port.Values?.Length >= 6).ToArray();
            var names = new HashSet<string>(valid.Select(port => port.Name), StringComparer.Ordinal);
            foreach (var name in _portGuides.Keys.Where(name => !names.Contains(name)).ToArray())
            {
                _portGuides[name].RemoveFrom(PortMarkersOverlay);
                _portGuides.Remove(name);
            }

            var placedNames = new HashSet<string>(declaredPlacements.Select(port => port.Name), StringComparer.Ordinal);
            var unplaced = _portNames.Where(port => !placedNames.Contains(port.Key)).Select(port => port.Value).ToArray();
            var unresolved = _portNames.Where(port => placedNames.Contains(port.Key) && !names.Contains(port.Key))
                .Select(port => port.Value).ToArray();
            var notices = new List<string>();
            if (unplaced.Length != 0)
                notices.Add("Без положения: " + string.Join(", ", unplaced));
            if (unresolved.Length != 0)
                notices.Add("Положение не вычислено: " + string.Join(", ", unresolved));
            UnplacedPortsText.Text = string.Join(Environment.NewLine, notices);
            TogglePortsButton.IsEnabled = _portNames.Count != 0;
            if (!TogglePortsButton.IsEnabled)
                _showPortMarkers = true;
            UpdatePortVisibility();
            _selectedPort = selected;
            foreach (var (name, values) in valid)
            {
                if (!_portGuides.TryGetValue(name, out var guide))
                {
                    guide = new PortGuide(PortMarkersOverlay);
                    _portGuides.Add(name, guide);
                }
                bool isSelected = name == selected;
                guide.SetPlacement(new Point3D(values[0], values[1], values[2]),
                    new Vector3D(values[3], values[4], values[5]),
                    isSelected ? GetSelectedPortBrush() : Brushes.DeepSkyBlue, isSelected ? 1 : 0);
            }

            if (draftOrigin.HasValue && _draftPortGuide == null)
                _draftPortGuide = new PortGuide(PortMarkersOverlay);
            _draftPortGuide?.SetPlacement(draftOrigin, null, GetSelectedPortBrush(), 2);
            RefreshGuides();
        }

        internal void ShowPortGhost(Point3D? origin, Vector3D? axis)
        {
            if (origin.HasValue && _portGhost == null)
                _portGhost = new PortGuide(PortMarkersOverlay, opacity: 0.55);
            if (_portGhost == null)
                return;
            _portGhost.SetPlacement(origin, axis, GetSelectedPortBrush(), 3);
            _portGhost.Refresh(_showPortMarkers ? GetGuideProjection() : null);
        }

        private string HitPortMarker(Point point)
        {
            if (!_showPortMarkers)
                return null;
            string nearest = null;
            double distance = PortHitRadius * PortHitRadius;
            foreach (var entry in _portGuides)
            {
                double candidate = entry.Value.DistanceSquared(point);
                if (candidate < distance || (candidate == distance && (nearest == null || entry.Key == _selectedPort)))
                {
                    distance = candidate;
                    nearest = entry.Key;
                }
            }
            return nearest;
        }

        private void TogglePortMarkers(object sender, RoutedEventArgs args)
        {
            if (!TogglePortsButton.IsEnabled)
                return;
            _showPortMarkers = !_showPortMarkers;
            UpdatePortVisibility();
            ClearPortHover();
            RefreshGuides();
        }

        private void UpdatePortVisibility()
        {
            TogglePortsButton.Content = _showPortMarkers ? "Скрыть порты" : "Показать порты";
            UnplacedPortsNotice.Visibility = _showPortMarkers && UnplacedPortsText.Text.Length != 0
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdatePortHover(Point point)
        {
            var name = IsPickingWorkPlanePoint ? null : HitPortMarker(point);
            if (name == null)
            {
                ClearPortHover();
                return;
            }
            PortHoverText.Text = _portNames.TryGetValue(name, out var label) ? label : name;
            PortHoverNotice.Visibility = Visibility.Visible;
        }

        private void ClearPortHover() => PortHoverNotice.Visibility = Visibility.Collapsed;

        private Brush GetSelectedPortBrush()
        {
            if (_selectedPortBrush == null)
            {
                var brush = new SolidColorBrush(SelectedEdges.Color);
                brush.Freeze();
                _selectedPortBrush = brush;
            }
            return _selectedPortBrush;
        }

        private void RefreshPortGuide(ViewportProjection projection)
        {
            if (!_showPortMarkers)
                projection = null;
            foreach (var guide in _portGuides.Values)
                guide.Refresh(projection);
            _draftPortGuide?.Refresh(projection);
            _portGhost?.Refresh(projection);
        }
    }
}
