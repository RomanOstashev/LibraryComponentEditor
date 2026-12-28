using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void BatchRemoval()
        {
            using (var parser = new LuaDiagnostics())
            {
                const string source = @"-- preserve this comment
local p = Placement3D(Point3D(100, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0))
local a = CreateBlock(100, 100, 100):Scale(Point3D(0, 0, 0), 2, 1, 1):Transform(p:GetMatrix())
local b = CreateBlock(20, 20, 20)
local result = Subtract(a, b)
local g = ModelGeometry()
g:AddSolid(result)
Style.SetDetailedGeometry(g)
Style.GetPort(""Control""):SetPlacement(Placement3D(Point3D(0, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
Style.GetPort(""Control""):SetPipeParameters(PipeConnectorType.Flange, 50)
";
                var document = new LuaConstructionDocument(parser);
                document.Refresh(source, parser.Analyze(source));
                Check(document.IsCurrent(source), document.Status);
                var targets = document.Model.Nodes.Select(node => node.Id).Where(id => document.CanRemove(source, id)).ToArray();
                var removed = document.PrepareBatchRemoval(source, targets, new[] { "Control" }, out var error);
                Check(removed != null, error ?? "Multi-removal failed.");
                Check(document.IsCurrent(source) && document.Model.ResultSolids.Count == 1, "Preparing removal mutated the original model.");
                Check(removed.Snapshot.Model.Nodes.All(node => !removed.Snapshot.Model.ResultSolids.Contains(node))
                    && !removed.Text.Contains("CreateBlock") && !removed.Text.Contains("Subtract(")
                    && !removed.Text.Contains("SetPipeParameters") && !removed.Text.Contains("SetPlacement")
                    && !removed.Text.Contains("AddSolid") && removed.Text.Contains("-- preserve this comment"),
                    "Removing the whole tree left a construction or destroyed neighboring Lua.");

                string protectedSource = source + "\nlocal function keep() return b end\n";
                document.Refresh(protectedSource, parser.Analyze(protectedSource));
                var protectedTargets = document.Model.Nodes.Select(node => node.Id)
                    .Where(id => document.CanRemove(protectedSource, id)).ToArray();
                Check(document.PrepareBatchRemoval(protectedSource, protectedTargets, new[] { "Control" }, out _) == null
                    && document.IsCurrent(protectedSource) && document.PlacedPortNames.Contains("Control"),
                    "A failed batch partially removed a port or construction.");

                const string renamed = @"local body = CreateBlock(100,100,100)
local renamed = -- declaration comment
    body:Shift(10,0,0):Scale(Point3D(0,0,0),2,1,--[[scale comment]]1)
local geometry = ModelGeometry()
geometry:AddSolid(renamed)
Style.SetDetailedGeometry(geometry)
";
                document.Refresh(renamed, parser.Analyze(renamed));
                Check(document.IsCurrent(renamed), document.Status);
                var undoAlias = document.PrepareCascadeRemoval(renamed, Id(document, "renamed"), out error);
                Check(undoAlias != null, error ?? "Could not remove a standalone transform chain.");
                Check(!undoAlias.Text.Contains("local renamed") && undoAlias.Text.Contains("geometry:AddSolid(body)")
                    && undoAlias.Text.Split(new[] { "declaration comment" }, System.StringSplitOptions.None).Length == 2
                    && undoAlias.Text.Split(new[] { "scale comment" }, System.StringSplitOptions.None).Length == 2,
                    "Removing a standalone transform lost or duplicated declaration or suffix comments.");

                document.Refresh(source, parser.Analyze(source));
                var released = document.PrepareBatchRemoval(source, new[] { Id(document, "result") }, new[] { "Control" }, out error);
                Check(released != null && released.Snapshot.Model.ResultSolids.Count == 2,
                    error ?? "Deleting only the Boolean result and port did not release unselected operands.");
            }
        }
    }
}
