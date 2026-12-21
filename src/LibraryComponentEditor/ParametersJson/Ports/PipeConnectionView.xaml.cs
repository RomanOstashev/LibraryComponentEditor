using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor
{
    public partial class PipeConnectionView : UserControl
    {
        private sealed class PipeChoice
        {
            public PipeChoice(string id, string label) { Id = id; Label = label; }
            public string Id { get; }
            public string Label { get; }
        }

        private readonly Func<string, string, string, string> _save;

        internal PipeConnectionView(string type, string diameter, string thread, string[] options,
            (string Value, string Label)[] connectorParameters, (string Value, string Label)[] threadParameters,
            string[] radii, Func<string, string, string, string> save)
        {
            InitializeComponent();
            _save = save;
            string[] labels = { "Сварное", "Фланцевое", "Обжимное", "Раструбное", "Резьбовое",
                "Быстросъёмное", "Клеевое", "Сварка плавлением", "Муфтовое с желобком" };
            ConnectorInput.ItemsSource = ParameterValues.CoreEnums["PipeConnectorType"]
                .Select((id, i) => new PipeChoice(id, labels[i]))
                .Concat(connectorParameters.Select(option => new PipeChoice(option.Value, option.Label))).ToArray();
            string[] sizes = { "¼", "⅜", "½", "¾", "1", "1¼", "1½", "2", "2½", "3", "3½", "4", "5", "6" };
            ThreadInput.ItemsSource = ParameterValues.CoreEnums["PipeThreadSize"]
                .Select((id, i) => new PipeChoice(id, sizes[i] + "″"))
                .Concat(threadParameters.Select(option => new PipeChoice(option.Value, option.Label))).ToArray();
            DiameterInput.ItemsSource = options;
            DiameterInput.Text = diameter ?? "";
            ThreadInput.SelectedValue = thread;
            ConnectorInput.SelectedValue = type ?? "Flange";

            GeometryRadii.Text = radii.Length == 0 ? "Геометрический радиус: в модели нет отображаемых цилиндров."
                : "Геометрические радиусы цилиндров (не DN): " + string.Join("; ", radii);
        }

        private void ConnectorChanged(object sender, SelectionChangedEventArgs args)
        {
            if (ThreadFields == null)
                return;
            string connector = args.AddedItems.OfType<PipeChoice>().FirstOrDefault()?.Id;
            bool threaded = connector == "Thread";
            bool bound = connector?.StartsWith("=", StringComparison.Ordinal) == true;
            ThreadFields.Visibility = threaded || bound ? Visibility.Visible : Visibility.Collapsed;
            NumericFields.Visibility = threaded ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SaveConnection(object sender, RoutedEventArgs args)
        {
            string connector = (string)ConnectorInput.SelectedValue;
            string error = _save(connector, DiameterInput.Text, (string)ThreadInput.SelectedValue);
            ErrorText.Text = error ?? "";
        }
    }
}
