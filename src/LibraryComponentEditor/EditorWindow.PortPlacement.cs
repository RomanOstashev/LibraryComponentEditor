using System;
using System.Linq;
using System.Windows.Controls;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private void UpdatePortTool() => ModelingTools.SetPortAction(CanRunModelingAction && Ports.Entries.Any());

        private bool ConfirmPortDraftDiscard() => ModelingDraft.Draft?.IsPort != true || !HasDraftChanges
            || ConfirmationWindow.Confirm(this, "Несохранённое размещение",
                "Отбросить изменения в параметрах порта?", "Отбросить");

        private void RequestPortPlacement(Button button)
        {
            if (!CanRunModelingAction)
                return;

            var ports = Ports.Entries.ToArray();
            if (ports.Length == 1)
            {
                SelectPortForPlacement(ports[0].Name);
                return;
            }
            if (ports.Length == 0)
                return;

            var menu = new ContextMenu { PlacementTarget = button };
            foreach (var port in ports)
            {
                string name = port.Name;
                var item = new MenuItem { Header = port.Text, ToolTip = name };
                item.Click += (sender, args) => SelectPortForPlacement(name);
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        private void SelectPortForPlacement(string name)
        {
            if (!CanRunModelingAction || ModelingDraft.Draft?.PortName == name)
                return;
            Constructions.RestorePortSelection(name);
            _pickedSolid = null;
            Scene.SelectBody(null);
            OpenPortDraft(name);
        }

        private void OpenPortDraft(string name)
        {
            var fields = SourcesPane.GetPortFields(name, out string error);
            if (fields == null)
            {
                ShowConstructionStatus(error);
                return;
            }
            string title = Ports.Entries.FirstOrDefault(port => port.Name == name)?.Text ?? name;
            OpenModelingDraft(ConstructionDraft.ForPort(name, title, SourcesPane.LuaText,
                SourcesPane.PlacedPortNames.Contains(name, StringComparer.Ordinal), fields));
        }

        private void ApplyPortDraft(ConstructionDraft draft)
        {
            if (draft.IsPlacedPort && !draft.HasChanges)
                return;

            var error = SourcesPane.SavePortPlacement(draft.PortName, draft.SourceText, draft.Fields.Select(field => field.Text).ToArray());
            if (error != null)
            {
                ModelingDraft.ShowError(error);
                return;
            }
            ShowModelingDraft(null);
            Constructions.RestorePortSelection(draft.PortName);
            OpenPortDraft(draft.PortName);
        }

        private void RefreshPortMarker() => Scene.ShowPortMarker(SourcesPane.GetPortPreview(
            ModelingDraft.Draft?.PortName ?? Constructions.SelectedPortName ?? Ports.SelectedPortName));
    }
}
