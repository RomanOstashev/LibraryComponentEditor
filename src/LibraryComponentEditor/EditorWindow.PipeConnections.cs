using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private void ConfigurePipeTab(ConstructionDraft draft)
        {
            var port = draft?.IsPort == true ? Ports.Entries.FirstOrDefault(entry => entry.Name == draft.PortName) : null;
            ModelingDraft.SetPipeConnectionTab(PortsView.HasPipeCategory(port?.Json) ? () => CreatePipeConnectionContent(draft.PortName)
                : (System.Func<UIElement>)null);
        }

        private UIElement CreatePipeConnectionContent(string portName)
        {
            var existing = SourcesPane.ReadPipeConnection(portName, out string error);
            if (error != null)
                return new TextBlock { Text = error, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10) };

            string source = SourcesPane.LuaText;
            return new PipeConnectionView(existing.Type, existing.Diameter, SourcesPane.PipeDiameterOptions(),
                SourcesPane.PipeGeometryRadii(), (type, diameter) =>
                {
                    if (!CanRunModelingAction)
                        return "Сначала завершите текущее построение.";

                    string saveError = SourcesPane.SavePipeConnection(portName, source, type, diameter);
                    if (saveError != null)
                        return saveError;
                    OpenPortDraft(portName);
                    ModelingDraft.SelectPipeConnectionTab();
                    return null;
                });
        }
    }
}
