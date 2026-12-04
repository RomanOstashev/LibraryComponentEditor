using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml;

namespace LibraryComponentEditor
{
    public partial class ParametersView : UserControl
    {
        public const double ActionButtonWidth = 30;
        public static readonly Thickness PanePadding = new Thickness(8);
        public static readonly double MinimumPaneWidth =
            4 * ActionButtonWidth + PanePadding.Left + PanePadding.Right;
        private static readonly StringComparer DisplayOrder =
            StringComparer.Create(CultureInfo.GetCultureInfo("ru-RU"), false);

        private string _path;
        private ParameterCatalog _catalog;
        private ParameterEntry SelectedGroup => (ParameterEntry)GroupList.SelectedItem;
        private ParameterEntry SelectedParameter => (ParameterEntry)ParameterList.SelectedItem;

        public ParametersView()
        {
            InitializeComponent();
        }

        internal void SetTemplate(string path)
        {
            _path = path;
            GroupActions.IsEnabled = false;
            GroupList.ItemsSource = null;
            TryAction(() => ShowCatalog(new ParameterCatalog(StyleTemplateFiles.ReadDocument(path)), null, null));
        }

        private void ShowCatalog(ParameterCatalog catalog, string groupName, string parameterName)
        {
            _catalog = catalog;
            GroupActions.IsEnabled = true;
            SelectEntries(GroupList, catalog.Groups, groupName);
            SelectEntries(ParameterList, ParameterCatalog.Parameters(SelectedGroup), parameterName);
            ParameterActionsBar.IsEnabled = SelectedGroup != null;
        }

        private static void SelectEntries(ListBox list, IEnumerable<ParameterEntry> entries, string selectedName)
        {
            var sorted = entries.OrderBy(entry => entry.Text, DisplayOrder).ThenBy(entry => entry.Name,
                StringComparer.Ordinal).ToList();
            list.ItemsSource = sorted;
            list.SelectedItem = sorted.FirstOrDefault(entry => entry.Name == selectedName) ?? sorted.FirstOrDefault();
            if (list.SelectedItem != null)
                list.ScrollIntoView(list.SelectedItem);
        }

        private void GroupSelected(object sender, SelectionChangedEventArgs args)
        {
            SelectEntries(ParameterList, ParameterCatalog.Parameters(SelectedGroup), null);
            ParameterActionsBar.IsEnabled = SelectedGroup != null;
        }

        private bool EditsGroups(object sender) => ((Button)sender).TemplatedParent == GroupActions;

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
            TryAction(() => Change(parent, catalog => catalog.Duplicate(parent, original)));
        }

        private void DeleteEntry(object sender, RoutedEventArgs args)
        {
            bool groups = EditsGroups(sender);
            var parent = groups ? null : SelectedGroup;
            var original = groups ? SelectedGroup : SelectedParameter;
            string message = groups ? $"Удалить группу «{original.Text}» и все её параметры?"
                : $"Удалить параметр «{original.Text}»?";
            var dialog = new DeleteEntryWindow(groups ? "Удаление группы" : "Удаление параметра", message)
            {
                Owner = Window.GetWindow(this)
            };
            if (dialog.ShowDialog() != true)
                return;
            TryAction(() => Change(parent, catalog =>
            {
                catalog.Delete(parent, original);
                return null;
            }));
        }

        private void Change(ParameterEntry parent, Func<ParameterCatalog, ParameterEntry> action)
        {
            ParameterCatalog catalog = null;
            ParameterEntry changed = null;
            try
            {
                StyleTemplateFiles.UpdateDocument(_path, document =>
                {
                    catalog = new ParameterCatalog(document);
                    changed = action(catalog);
                });
            }
            catch (Exception error) when (IsFileError(error))
            {
                // Pick up external changes before the user retries a stale edit.
                TryAction(() => ShowCatalog(new ParameterCatalog(StyleTemplateFiles.ReadDocument(_path)),
                    SelectedGroup?.Name, SelectedParameter?.Name));
                throw;
            }
            ShowCatalog(catalog, parent == null ? changed?.Name : parent.Name, parent == null ? null : changed?.Name);
            StatusText.Text = "";
        }

        internal static bool IsFileError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is XmlException;
        }

        private void TryAction(Action action)
        {
            try
            {
                action();
                StatusText.Text = "";
            }
            catch (Exception error) when (IsFileError(error))
            {
                StatusText.Text = error.Message;
            }
        }
    }
}
