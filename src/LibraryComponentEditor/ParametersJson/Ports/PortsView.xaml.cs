using System;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class PortsView : UserControl
    {
        private string _path;
        private StyleEntryCatalog _catalog;
        private StyleEntry SelectedPort => (StyleEntry)PortList.SelectedItem;
        internal string SelectedPortName => SelectedPort?.Name;
        internal Func<StyleEntry, string> EditPlacement { get; set; }
        internal Action<string> RequireUnplacedPort { get; set; }
        internal event Action PortSelectionChanged;
        internal event Action<string, string, TemplateSelection?, TemplateSelection?> ChangeSaved;
        private TemplateSelection CurrentSelection => new TemplateSelection(TemplateSelectionKind.Port, SelectedPort?.Name);

        public PortsView()
        {
            InitializeComponent();
        }

        internal void SetTemplate(string path)
        {
            _path = path;
            PortActions.IsEnabled = false;
            PortList.ItemsSource = null;
            StyleEntryList.TryAction(StatusText, () => LoadPorts(null));
        }

        private void LoadPorts(string selectedName)
        {
            ShowPorts(StyleEntryCatalog.Load(_path, StyleEntryKind.Ports), selectedName);
        }

        internal void RestoreSelection(TemplateSelection selection) => ShowPorts(_catalog, selection.Name);

        private void ShowPorts(StyleEntryCatalog catalog, string selectedName)
        {
            _catalog = catalog;
            StyleEntryList.SelectEntries(PortList, catalog.RootEntries, selectedName);
            PortActions.IsEnabled = true;
        }

        private void NotifyPortSelection(object sender, SelectionChangedEventArgs args)
        {
            PlacePortButton.IsEnabled = SelectedPort != null;
            PortSelectionChanged?.Invoke();
        }

        private void PlacePort(object sender, RoutedEventArgs args)
        {
            if (SelectedPort != null)
                StatusText.Text = EditPlacement?.Invoke(SelectedPort) ?? "";
        }

        private void AddPort(object sender, RoutedEventArgs args) => OpenPort(null);

        private void EditPort(object sender, RoutedEventArgs args) => OpenPort(SelectedPort);

        private void OpenPort(StyleEntry original)
        {
            var dialog = new PortWindow(original, _catalog.UsedNames(null, original),
                draft =>
                {
                    if (original != null && original.Name != (string)draft.Element("name"))
                        RequireUnplacedPort?.Invoke(original.Name);
                    Change(catalog => catalog.Save(null, original, draft));
                })
            {
                Owner = Window.GetWindow(this)
            };
            dialog.ShowDialog();
        }

        private void CopyPort(object sender, RoutedEventArgs args)
        {
            var original = SelectedPort;
            StyleEntryList.TryAction(StatusText, () => Change(catalog => catalog.Duplicate(null, original)));
        }

        private void DeletePort(object sender, RoutedEventArgs args)
        {
            var original = SelectedPort;
            if (!ConfirmationWindow.Confirm(this, "Удаление порта", $"Удалить порт «{original.Text}»?", "Удалить"))
                return;
            StyleEntryList.TryAction(StatusText, () => Change(catalog =>
            {
                RequireUnplacedPort?.Invoke(original.Name);
                catalog.Delete(null, original);
                return null;
            }));
        }

        private void Change(Func<StyleEntryCatalog, StyleEntry> action)
        {
            var selection = CurrentSelection;
            StyleEntryList.CommitChange(_path, StyleEntryKind.Ports, action, StatusText,
                () => LoadPorts(SelectedPort?.Name),
                (catalog, changed) => ShowPorts(catalog, changed?.Name),
                (before, after) => ChangeSaved?.Invoke(before, after, selection, CurrentSelection));
        }
    }
}
