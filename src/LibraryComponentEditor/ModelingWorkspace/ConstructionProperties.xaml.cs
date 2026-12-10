using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class ConstructionProperties : TabControl
    {
        internal event Action EditRequested;

        public ConstructionProperties()
        {
            InitializeComponent();
        }

        internal void ShowSelection(ConstructionNode node, string caption, double[] values, bool canEdit)
        {
            Visibility = node == null ? Visibility.Collapsed : Visibility.Visible;
            EditButton.Visibility = values == null ? Visibility.Collapsed : Visibility.Visible;
            EditButton.IsEnabled = values != null && canEdit;
            if (node == null)
            {
                PropertyRows.ItemsSource = null;
                return;
            }

            var rows = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("Построение", caption),
                new KeyValuePair<string, string>("Имя в Lua", node.Name)
            };
            if (values != null)
                rows.AddRange(BoxPreview.CreateFields(values)
                    .Select(field => new KeyValuePair<string, string>(field.Label, field.Text + " мм")));
            PropertyRows.ItemsSource = rows;
        }

        private void RequestEdit(object sender, RoutedEventArgs args) => EditRequested?.Invoke();
    }
}
