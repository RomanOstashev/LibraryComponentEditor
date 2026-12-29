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
        internal Func<string, string, string, TemplateScriptEdit> PrepareReferenceEdit { get; set; }
        internal event Action<string, string, TemplateSelection?, TemplateSelection?, TemplateScriptEdit> LinkedChangeSaved;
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
            ShowCatalog(StyleEntryCatalog.Load(_path, StyleEntryKind.ParameterGroups), groupName, parameterName);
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
            var dialog = new ParameterEntryWindow(groups, original, _catalog.UsedNames(parent, original),
                draft =>
                {
                    string name = (string)draft.Element("name");
                    var script = original != null && original.Name != name ? PrepareEdit(parent, original, name) : null;
                    Change(parent, catalog => catalog.Save(parent, original, draft), script);
                });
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
            StyleEntryList.TryAction(StatusText, () =>
            {
                var script = PrepareEdit(parent, original, null);
                if (!ConfirmationWindow.Confirm(this, groups ? "Удаление группы" : "Удаление параметра", message, "Удалить", confirmOnEnter: true))
                    return;
                Change(parent, catalog =>
                {
                    catalog.Delete(parent, original);
                    return null;
                }, script);
            });
        }

        private TemplateScriptEdit PrepareEdit(StyleEntry parent, StyleEntry original, string name) =>
            PrepareReferenceEdit?.Invoke(parent?.Name ?? original.Name, parent == null ? null : original.Name, name);

        private void Change(StyleEntry parent, Func<StyleEntryCatalog, StyleEntry> action, TemplateScriptEdit script = null)
        {
            var selection = CurrentSelection;
            StyleEntryList.CommitChange(_path, StyleEntryKind.ParameterGroups, action, StatusText,
                () => LoadCatalog(SelectedGroup?.Name, SelectedParameter?.Name),
                (catalog, changed) => ShowCatalog(catalog, parent == null ? changed?.Name : parent.Name,
                    parent == null ? null : changed?.Name),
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
