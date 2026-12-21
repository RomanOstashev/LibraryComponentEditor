using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Threading;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        internal event Action PortEditFinished;
        internal event Action InitialPortApplyRequested;
        internal Func<string, string> ReassignPort { get; set; }
        internal bool HasPendingPortInput => Draft?.IsPort == true && _editingInput != null;

        internal void SetPortChoices(IEnumerable<StyleEntry> ports)
        {
            ChangeDraftState(() =>
            {
                var entries = ports.OrderBy(port => port.Text).ThenBy(port => port.Name, StringComparer.Ordinal).ToArray();
                PortChoice.ItemsSource = entries;
                PortChoice.SelectedValue = Draft?.PortName;
                PortChoice.IsEnabled = Draft?.IsPlacedPort == true && entries.Length > 1;
            });
        }

        private void ChoosePort(object sender, SelectionChangedEventArgs args)
        {
            if (_changingDraft || Draft?.IsPlacedPort != true
                || !(args.AddedItems.OfType<StyleEntry>().FirstOrDefault() is StyleEntry selected)
                || selected.Name == Draft.PortName)
                return;
            var draft = Draft;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (Draft != draft || !ReferenceEquals(PortChoice.SelectedItem, selected))
                    return;
                string error = ReassignPort?.Invoke(selected.Name);
                if (error == null)
                    return;
                ChangeDraftState(() => PortChoice.SelectedValue = draft.PortName);
                ShowError(error);
            }));
        }
    }
}
