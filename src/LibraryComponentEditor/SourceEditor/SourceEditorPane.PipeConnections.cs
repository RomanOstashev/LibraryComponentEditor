using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.SourceEditor
{
    public partial class SourceEditorPane
    {
        private bool TryReadPipeSources(string port, out string error)
        {
            if (!TryReadPortSources(port, out error))
                return false;
            if (HasSavedPipeCategory(port))
                return true;
            error = "Подключение доступно только порту трубопроводной системы.";
            return false;
        }

        private bool HasSavedPipeCategory(string port) => PortsView.HasPipeCategory(
            ParametersDocument.ReadSource(ParametersSource.SavedText).Element("ports")?.Elements("item")
                .Single(item => (string)item.Element("name") == port));

        internal (string Type, string Diameter, string Thread) ReadPipeConnection(string port, out string error) =>
            TryReadPipeSources(port, out error) ? _luaDocument.ReadPipeConnection(LuaText, port, out error) : default;

        internal (string Value, string Label)[] PipeEnumOptions(string type) => _luaDocument.PipeEnumOptions(type);

        internal string[] PipeDiameterOptions()
        {
            var options = TrialOptions.Where(option => option.Type != "Angle").ToArray();
            return options.Select(option => "=" + ParameterFormula.DisplayPath(option, options)).ToArray();
        }

        internal string[] PipeGeometryRadii() => ResultBodies.Where(body => body.Shape.Operation == LuaPrimitiveSignatures.CylinderOperation)
            .Select(body => $"{_luaDocument.Model.GetNode(body.Id).Name}: {body.Shape.Values[0]:G} мм").ToArray();

        internal string SavePipeConnection(string port, string expectedScript, string type, string diameter, string thread)
        {
            if (!TryReadPipeSources(port, out string error))
                return error;
            if (LuaText != expectedScript)
                return "Исходник Lua изменился. Откройте подключение заново.";
            var change = _luaDocument.PreparePipeConnection(LuaText, port, type, diameter, thread, out error);
            if (change == null)
                return error;
            if (change.Text == LuaText)
                return null;
            var selection = new TemplateSelection(TemplateSelectionKind.Port, port);
            return TryCommitModelingChange(LuaText, change, selection, selection, out error) ? null : error;
        }
    }
}
