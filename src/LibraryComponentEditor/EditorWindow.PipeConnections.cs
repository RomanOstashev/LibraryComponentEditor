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
            ModelingDraft.SetPipeConnectionTab(PortsView.HasPipeCategory(port?.Json) ? () => CreatePipeConnectionContent(draft)
                : (System.Func<UIElement>)null);
        }

        private UIElement CreatePipeConnectionContent(ConstructionDraft draft)
        {
            string portName = draft.PortName;
            var existing = SourcesPane.ReadPipeConnection(portName, out string error);
            if (error != null)
                return new TextBlock { Text = error, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10) };

            string source = SourcesPane.LuaText;
            return new PipeConnectionView(existing.Type, existing.Diameter, existing.Thread, SourcesPane.PipeDiameterOptions(),
                SourcesPane.PipeEnumOptions("PipeConnectorType"), SourcesPane.PipeEnumOptions("PipeThreadSize"),
                SourcesPane.PipeGeometryRadii(), (type, diameter, thread) =>
                {
                    if (!CanRunModelingAction || ModelingDraft.Draft != draft)
                        return "Сначала завершите текущее построение.";

                    string saveError = SourcesPane.SavePipeConnection(portName, source, type, diameter, thread);
                    if (saveError != null)
                        return saveError;
                    source = SourcesPane.LuaText;
                    draft.RefreshPortSource(source);
                    UpdateModelingActions();
                    return null;
                });
        }
    }
}
