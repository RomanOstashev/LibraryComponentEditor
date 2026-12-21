using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private void EditPipeConnection(StyleEntry port)
        {
            if (!CanRunModelingAction)
            {
                ShowConstructionStatus("Сначала завершите текущее построение.");
                return;
            }

            var existing = SourcesPane.ReadPipeConnection(port.Name, out string error);
            if (error != null)
            {
                ShowConstructionStatus(error);
                return;
            }

            string source = SourcesPane.LuaText;
            var dialog = new PipeConnectionWindow(existing.Type, existing.Diameter, SourcesPane.PipeDiameterOptions(),
                SourcesPane.PipeGeometryRadii(), (type, diameter) => SourcesPane.SavePipeConnection(port.Name, source, type, diameter)) { Owner = this };
            if (dialog.ShowDialog() == true && ModelingDraft.Draft?.IsPort == true)
            {
                string openPort = ModelingDraft.Draft.PortName;
                ShowModelingDraft(null);
                OpenPortDraft(openPort);
            }
        }
    }
}
