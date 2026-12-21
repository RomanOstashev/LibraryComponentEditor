using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LibraryComponentEditor
{
    public partial class PortPlacementWindow : Window
    {
        private readonly TextBox[] _fields;
        private readonly Func<string[], string> _save;

        internal PortPlacementWindow(string title, string[] values, Func<string[], string> save)
        {
            InitializeComponent();
            PortTitle.Text = title;
            _save = save;
            string[] groups = { "Начало, мм", "Локальная Z", "Локальная X" };
            string[] axes = { "X", "Y", "Z" };
            _fields = new TextBox[values.Length];
            for (int i = 0; i < _fields.Length; i++)
            {
                string label = $"{groups[i / 3]}: {axes[i % 3]}";
                var panel = new StackPanel { Margin = new Thickness(0, 0, 7, 5) };
                panel.Children.Add(new TextBlock { Text = label });
                var field = _fields[i] = new TextBox { Text = values[i] };
                AutomationProperties.SetName(field, label);
                panel.Children.Add(field);
                PlacementFields.Children.Add(panel);
            }
            Loaded += (sender, args) => _fields[0].Focus();
        }

        private void ApplyPlacement(object sender, RoutedEventArgs args)
        {
            string error = _save(_fields.Select(field => field.Text).ToArray());
            if (error == null)
                DialogResult = true;
            else
                PlacementError.Text = error;
        }
    }
}
