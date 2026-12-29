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

        internal static void CommitChange(string path, StyleEntryKind kind, Func<StyleEntryCatalog, StyleEntry> change,
            TextBlock status, Action reload, Action<StyleEntryCatalog, StyleEntry> showResult,
            Func<TemplateSelection> currentSelection,
            Action<string, string, TemplateSelection?, TemplateSelection?> changeSaved,
            Action<string, string, TemplateSelection?, TemplateSelection?, TemplateScriptEdit> linkedChangeSaved,
            TemplateScriptEdit script = null)
        {
            var previousSelection = currentSelection();
            (string Before, string After) texts = default;
            (StyleEntryCatalog Catalog, StyleEntry Changed) result;
            try
            {
                result = StyleEntryCatalog.Update(path, kind, change, (before, after) => texts = (before, after), script);
            }
            catch (Exception error) when (FileErrors.IsExpected(error))
            {
                // Pick up external changes before the user retries a stale edit.
                TryAction(status, reload);
                throw;
            }

            // Refresh selection before reporting the change to the template history.
            showResult(result.Catalog, result.Changed);
            status.Text = "";
            if (texts.Before == null)
                return;
            if (script?.HasChanges == true)
                linkedChangeSaved?.Invoke(texts.Before, texts.After, previousSelection, currentSelection(), script);
            else
                changeSaved?.Invoke(texts.Before, texts.After, previousSelection, currentSelection());
        }

        internal static void SaveDialog(Window window, TextBlock status, Action commit)
        {
            TryAction(status, () =>
            {
                commit();
                window.DialogResult = true;
            }, "Не удалось сохранить. ");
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
