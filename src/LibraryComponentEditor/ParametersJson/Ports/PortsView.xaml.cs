using System;
using System.Collections.Generic;
using System.Linq;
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
        internal IEnumerable<StyleEntry> Entries => _catalog?.RootEntries ?? Array.Empty<StyleEntry>();
        internal Action<string> RequireUnplacedPort { get; set; }
        internal Action RequireCleanPortDraft { get; set; }
        internal Func<string, string, bool, TemplateScriptEdit> PrepareScriptEdit { get; set; }
        internal event Action<string, string, TemplateSelection?, TemplateSelection?, TemplateScriptEdit> LinkedChangeSaved;
        internal event Action PortSelectionChanged;
        internal static bool HasPipeCategory(System.Xml.Linq.XElement port) =>
            port?.Element("systemCategories")?.Elements("item").Any(value =>
                PortCategory.All.Any(category => category.Family == PortCategory.Pipe && category.Id == (string)value)) == true;

        internal event Action<string, string, TemplateSelection?, TemplateSelection?> ChangeSaved;
        private TemplateSelection CurrentSelection => new TemplateSelection(TemplateSelectionKind.Port, SelectedPort?.Name);

        public PortsView()
        {
            InitializeComponent();
        }

        internal void ShowPlacementStatus(string text)
        {
            PlacementStatus.Text = text ?? "";
            PlacementStatus.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        internal void SetTemplate(string path)
        {
            _path = path;
            _catalog = null;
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
            PortSelectionChanged?.Invoke();
        }

        private void NotifyPortSelection(object sender, SelectionChangedEventArgs args)
        {
            PortSelectionChanged?.Invoke();
        }

        private void AddPort(object sender, RoutedEventArgs args) => OpenPort(null);

        private void EditPort(object sender, RoutedEventArgs args) => OpenPort(SelectedPort);

        private void OpenPort(StyleEntry original)
        {
            var dialog = new PortWindow(original, _catalog.UsedNames(null, original),
                draft =>
                {
                    string name = (string)draft.Element("name");
                    bool removePipe = HasPipeCategory(original?.Json) && !HasPipeCategory(draft);
                    TemplateScriptEdit script = null;
                    if (original != null && (original.Name != name || removePipe))
                    {
                        RequireCleanPortDraft?.Invoke();
                        script = PrepareScriptEdit?.Invoke(original.Name, name, removePipe);
                    }
                    Change(catalog => catalog.Save(null, original, draft), script);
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
            if (!ConfirmationWindow.Confirm(this, "Удаление порта", $"Удалить порт «{original.Text}»?", "Удалить", confirmOnEnter: true))
                return;
            StyleEntryList.TryAction(StatusText, () => Change(catalog =>
            {
                RequireUnplacedPort?.Invoke(original.Name);
                catalog.Delete(null, original);
                return null;
            }));
        }

        private void Change(Func<StyleEntryCatalog, StyleEntry> action, TemplateScriptEdit script = null)
        {
            var selection = CurrentSelection;
            StyleEntryList.CommitChange(_path, StyleEntryKind.Ports, action, StatusText,
                () => LoadPorts(SelectedPort?.Name),
                (catalog, changed) => ShowPorts(catalog, changed?.Name),
                (before, after) =>
                {
                    if (script?.HasChanges == true)
                        LinkedChangeSaved?.Invoke(before, after, selection, CurrentSelection, script);
                    else
                        ChangeSaved?.Invoke(before, after, selection, CurrentSelection);
                }, script);
        }
    }
}
