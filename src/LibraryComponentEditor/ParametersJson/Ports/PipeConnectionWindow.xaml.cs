using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor
{
    public partial class PipeConnectionWindow : Window
    {
        private readonly Func<string, string, string> _save;

        internal PipeConnectionWindow(string type, string diameter, string[] options, string[] radii,
            Func<string, string, string> save)
        {
            InitializeComponent();
            _save = save;
            string[] labels = { "Сварное", "Фланцевое", "Обжимное", "Раструбное", "Резьбовое",
                "Быстросъёмное", "Клеевое", "Сварка плавлением", "Муфтовое с желобком" };
            ConnectorInput.ItemsSource = ParameterValues.CoreEnums["PipeConnectorType"]
                .Select((id, i) => new { Id = id, Label = labels[i] }).ToArray();
            string[] sizes = { "¼", "⅜", "½", "¾", "1", "1¼", "1½", "2", "2½", "3", "3½", "4", "5", "6" };
            ThreadInput.ItemsSource = ParameterValues.CoreEnums["PipeThreadSize"]
                .Select((id, i) => new { Id = id, Label = sizes[i] + "″" }).ToArray();
            DiameterInput.ItemsSource = options;
            DiameterInput.Text = type == "Thread" ? "" : diameter ?? "";
            ThreadInput.SelectedValue = type == "Thread" ? diameter : null;
            ConnectorInput.SelectedValue = type ?? "Flange";

            GeometryRadii.Text = radii.Length == 0 ? "Геометрический радиус: в модели нет отображаемых цилиндров."
                : "Геометрические радиусы цилиндров (не DN): " + string.Join("; ", radii);
        }

        private void ConnectorChanged(object sender, SelectionChangedEventArgs args)
        {
            if (ThreadFields == null)
                return;
            bool threaded = (string)ConnectorInput.SelectedValue == "Thread";
            ThreadFields.Visibility = threaded ? Visibility.Visible : Visibility.Collapsed;
            NumericFields.Visibility = threaded ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SaveConnection(object sender, RoutedEventArgs args)
        {
            string connector = (string)ConnectorInput.SelectedValue;
            string error = _save(connector, connector == "Thread" ? (string)ThreadInput.SelectedValue : DiameterInput.Text);
            if (error == null)
                DialogResult = true;
            else
                ErrorText.Text = error;
        }
    }
}
