using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace LibraryComponentEditor.ModelingWorkspace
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
        private (string Connector, string Diameter, string Thread) _lastSaved;
        private bool _ready;
        private bool _saveQueued;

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

            _lastSaved = ReadInput();
            _ready = true;
            GeometryRadii.Text = radii.Length == 0 ? "Геометрический радиус: в модели нет отображаемых цилиндров."
                : "Геометрические радиусы цилиндров (не DN): " + string.Join("; ", radii);
        }

        private void ConnectorChanged(object sender, SelectionChangedEventArgs args)
        {
            if (ThreadInput == null)
                return;
            string connector = args.AddedItems.OfType<PipeChoice>().FirstOrDefault()?.Id;
            var fields = FieldsFor(connector);
            ThreadInput.Visibility = ThreadLabel.Visibility = fields.Thread ? Visibility.Visible : Visibility.Collapsed;
            DiameterInput.Visibility = DiameterLabel.Visibility = fields.Diameter ? Visibility.Visible : Visibility.Collapsed;
            QueueSave();
        }

        private void ValueChanged(object sender, SelectionChangedEventArgs args) => QueueSave();

        private void QueueSave()
        {
            if (!_ready || _saveQueued)
                return;
            _saveQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                _saveQueued = false;
                if (IsLoaded)
                    ApplyInput();
            }));
        }

        private void DiameterFocusLost(object sender, KeyboardFocusChangedEventArgs args)
        {
            if (!DraftInputGuard.IsActive(this) && !DiameterInput.IsDropDownOpen && !DiameterInput.IsKeyboardFocusWithin)
                ApplyInput();
        }

        private void DiameterKeyDown(object sender, KeyEventArgs args)
        {
            if (args.Key == Key.Enter && !DiameterInput.IsDropDownOpen)
            {
                ApplyInput();
                args.Handled = true;
            }
        }

        private (string Connector, string Diameter, string Thread) ReadInput()
        {
            string connector = ConnectorInput.SelectedValue as string;
            var fields = FieldsFor(connector);
            return (connector, fields.Diameter ? DiameterInput.Text : null,
                fields.Thread ? ThreadInput.SelectedValue as string : null);
        }

        private static (bool Diameter, bool Thread) FieldsFor(string connector) =>
            (connector != "Thread", connector == "Thread" || connector?.StartsWith("=", StringComparison.Ordinal) == true);

        private void ApplyInput()
        {
            if (!_ready)
                return;
            var input = ReadInput();
            if (input.Equals(_lastSaved))
            {
                ErrorText.Text = "";
                return;
            }
            string error = _save(input.Connector, input.Diameter, input.Thread);
            if (error == null)
                _lastSaved = input;
            ErrorText.Text = error ?? "";
        }
    }
}
