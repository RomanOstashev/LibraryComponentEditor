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
            ShowPorts(StyleEntryCatalog.Load(_path, ports: true), selectedName);
        }

        internal void RestoreSelection(TemplateSelection selection) => ShowPorts(_catalog, selection.Name);

        private void ShowPorts(StyleEntryCatalog catalog, string selectedName)
        {
            _catalog = catalog;
            StyleEntryList.SelectEntries(PortList, catalog.RootEntries, selectedName);
            PortActions.IsEnabled = true;
        }

        private void AddPort(object sender, RoutedEventArgs args) => OpenPort(null);

        private void EditPort(object sender, RoutedEventArgs args) => OpenPort(SelectedPort);

        private void OpenPort(StyleEntry original)
        {
            var dialog = new PortWindow(original, _catalog.UsedNames(true, original),
                draft => Change(catalog => catalog.Save(null, original, draft)))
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
                catalog.Delete(null, original);
                return null;
            }));
        }

        private void Change(Func<StyleEntryCatalog, StyleEntry> action)
        {
            var selection = CurrentSelection;
            (string Before, string After) texts = default;
            var result = StyleEntryList.Update(_path, true, action, StatusText,
                () => LoadPorts(SelectedPort?.Name), (before, after) => texts = (before, after));
            ShowPorts(result.Catalog, result.Changed?.Name);
            StatusText.Text = "";
            if (texts.Before != null)
                ChangeSaved?.Invoke(texts.Before, texts.After, selection, CurrentSelection);
        }
    }
}
