using System;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor
{
    public partial class PortsView : UserControl
    {
        private string _path;
        private StyleEntryCatalog _catalog;
        private StyleEntry SelectedPort => (StyleEntry)PortList.SelectedItem;

        public PortsView()
        {
            InitializeComponent();
        }

        internal void SetTemplate(string path)
        {
            _path = path;
            PortActions.IsEnabled = false;
            PortList.ItemsSource = null;
            TryAction(() => LoadPorts(null));
        }

        private void LoadPorts(string selectedName)
        {
            ShowPorts(new StyleEntryCatalog(StyleTemplateFiles.ReadDocument(_path), ports: true), selectedName);
        }

        private void ShowPorts(StyleEntryCatalog catalog, string selectedName)
        {
            _catalog = catalog;
            ParametersView.SelectEntries(PortList, catalog.RootEntries, selectedName);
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
            TryAction(() => Change(catalog => catalog.Duplicate(null, original)));
        }

        private void DeletePort(object sender, RoutedEventArgs args)
        {
            var original = SelectedPort;
            var dialog = new DeleteEntryWindow("Удаление порта", $"Удалить порт «{original.Text}»?")
            {
                Owner = Window.GetWindow(this)
            };
            if (dialog.ShowDialog() != true)
                return;
            TryAction(() => Change(catalog =>
            {
                catalog.Delete(null, original);
                return null;
            }));
        }

        private void Change(Func<StyleEntryCatalog, StyleEntry> action)
        {
            StyleEntryCatalog catalog = null;
            StyleEntry changed = null;
            try
            {
                StyleTemplateFiles.UpdateDocument(_path, document =>
                {
                    catalog = new StyleEntryCatalog(document, ports: true);
                    changed = action(catalog);
                });
            }
            catch (Exception error) when (ParametersView.IsFileError(error))
            {
                TryAction(() => LoadPorts(SelectedPort?.Name));
                throw;
            }
            ShowPorts(catalog, changed?.Name);
            StatusText.Text = "";
        }

        private void TryAction(Action action)
        {
            try
            {
                action();
                StatusText.Text = "";
            }
            catch (Exception error) when (ParametersView.IsFileError(error))
            {
                StatusText.Text = error.Message;
            }
        }
    }
}
