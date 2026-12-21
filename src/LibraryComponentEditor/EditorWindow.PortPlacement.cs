using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private string EditPortPlacement(StyleEntry port)
        {
            if (!CanRunModelingAction)
                return "Завершите или отмените текущее построение.";
            var fields = SourcesPane.GetPortFields(port.Name, out string error);
            if (fields == null)
                return error;

            string source = SourcesPane.LuaText;
            var dialog = new PortPlacementWindow(port.Text, fields,
                values => SourcesPane.SavePortPlacement(port.Name, source, values)) { Owner = this };
            dialog.ShowDialog();
            return null;
        }

        private void RefreshPortMarker() => Scene.ShowPortMarker(SourcesPane.GetPortPreview(Ports.SelectedPortName));
    }
}
