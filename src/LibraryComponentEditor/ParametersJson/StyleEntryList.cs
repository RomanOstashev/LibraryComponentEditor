using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.ParametersJson
{
    public static class StyleEntryList
    {
        public static readonly Thickness PanePadding = new Thickness(8);
        public static readonly double MinimumPaneWidth =
            4 * EntryActions.ButtonWidth + PanePadding.Left + PanePadding.Right;
        private static readonly StringComparer DisplayOrder =
            StringComparer.Create(CultureInfo.GetCultureInfo("ru-RU"), false);

        internal static void SelectEntries(ListBox list, IEnumerable<StyleEntry> entries, string selectedName)
        {
            var sorted = entries.OrderBy(entry => entry.Text, DisplayOrder).ThenBy(entry => entry.Name,
                StringComparer.Ordinal).ToList();
            list.ItemsSource = sorted;
            list.SelectedItem = sorted.FirstOrDefault(entry => entry.Name == selectedName) ?? sorted.FirstOrDefault();
            if (list.SelectedItem != null)
                list.ScrollIntoView(list.SelectedItem);
        }

        internal static (StyleEntryCatalog Catalog, StyleEntry Changed) Update(
            string path, bool ports, Func<StyleEntryCatalog, StyleEntry> change, TextBlock status, Action reload,
            Action<string, string> committed)
        {
            try
            {
                return StyleEntryCatalog.Update(path, ports, change, committed);
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                // Pick up external changes before the user retries a stale edit.
                TryAction(status, reload);
                throw;
            }
        }

        internal static void TryAction(TextBlock status, Action action, string errorPrefix = "")
        {
            try
            {
                action();
                status.Text = "";
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                status.Text = errorPrefix + error.Message;
            }
        }
    }
}
