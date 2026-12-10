using System;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class ParametersView : UserControl
    {
        private string _path;
        private StyleEntryCatalog _catalog;
        private StyleEntry SelectedGroup => (StyleEntry)GroupList.SelectedItem;
        private StyleEntry SelectedParameter => (StyleEntry)ParameterList.SelectedItem;
        internal event Action<string, string, TemplateSelection?, TemplateSelection?> ChangeSaved;
        private TemplateSelection CurrentSelection =>
            new TemplateSelection(TemplateSelectionKind.Parameters, SelectedParameter?.Name, SelectedGroup?.Name);

        public ParametersView()
        {
            InitializeComponent();
        }

        internal void SetTemplate(string path)
        {
            _path = path;
            GroupActions.IsEnabled = false;
            GroupList.ItemsSource = null;
            StyleEntryList.TryAction(StatusText, () => LoadCatalog(null, null));
        }

        private void LoadCatalog(string groupName, string parameterName)
        {
            ShowCatalog(StyleEntryCatalog.Load(_path), groupName, parameterName);
        }

        internal void RestoreSelection(TemplateSelection selection) => ShowCatalog(_catalog, selection.Group, selection.Name);

        private void ShowCatalog(StyleEntryCatalog catalog, string groupName, string parameterName)
        {
            _catalog = catalog;
            GroupActions.IsEnabled = true;
            StyleEntryList.SelectEntries(GroupList, catalog.RootEntries, groupName);
            StyleEntryList.SelectEntries(ParameterList, StyleEntryCatalog.Parameters(SelectedGroup), parameterName);
            ParameterActionsBar.IsEnabled = SelectedGroup != null;
        }

        private void GroupSelected(object sender, SelectionChangedEventArgs args)
        {
            StyleEntryList.SelectEntries(ParameterList, StyleEntryCatalog.Parameters(SelectedGroup), null);
            ParameterActionsBar.IsEnabled = SelectedGroup != null;
        }

        private bool EditsGroups(object sender) => sender == GroupActions;

        private void AddEntry(object sender, RoutedEventArgs args) => OpenEntry(EditsGroups(sender), false);

        private void EditEntry(object sender, RoutedEventArgs args) => OpenEntry(EditsGroups(sender), true);

        private void OpenEntry(bool groups, bool edit)
        {
            var parent = groups ? null : SelectedGroup;
            var original = edit ? (groups ? SelectedGroup : SelectedParameter) : null;
            var dialog = new ParameterEntryWindow(groups, original, _catalog.UsedNames(groups, original),
                draft => Change(parent, catalog => catalog.Save(parent, original, draft)));
            dialog.Owner = Window.GetWindow(this);
            dialog.ShowDialog();
        }

        private void CopyEntry(object sender, RoutedEventArgs args)
        {
            bool groups = EditsGroups(sender);
            var parent = groups ? null : SelectedGroup;
            var original = groups ? SelectedGroup : SelectedParameter;
            StyleEntryList.TryAction(StatusText, () => Change(parent, catalog => catalog.Duplicate(parent, original)));
        }

        private void DeleteEntry(object sender, RoutedEventArgs args)
        {
            bool groups = EditsGroups(sender);
            var parent = groups ? null : SelectedGroup;
            var original = groups ? SelectedGroup : SelectedParameter;
            string message = groups ? $"Удалить группу «{original.Text}» и все её параметры?"
                : $"Удалить параметр «{original.Text}»?";
            if (!ConfirmationWindow.Confirm(this, groups ? "Удаление группы" : "Удаление параметра", message, "Удалить"))
                return;
            StyleEntryList.TryAction(StatusText, () => Change(parent, catalog =>
            {
                catalog.Delete(parent, original);
                return null;
            }));
        }

        private void Change(StyleEntry parent, Func<StyleEntryCatalog, StyleEntry> action)
        {
            var selection = CurrentSelection;
            (string Before, string After) texts = default;
            var result = StyleEntryList.Update(_path, false, action, StatusText,
                () => LoadCatalog(SelectedGroup?.Name, SelectedParameter?.Name), (before, after) => texts = (before, after));
            string changedName = result.Changed?.Name;
            ShowCatalog(result.Catalog, parent == null ? changedName : parent.Name, parent == null ? null : changedName);
            StatusText.Text = "";
            if (texts.Before != null)
                ChangeSaved?.Invoke(texts.Before, texts.After, selection, CurrentSelection);
        }
    }
}
