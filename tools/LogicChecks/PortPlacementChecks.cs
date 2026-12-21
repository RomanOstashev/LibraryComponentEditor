using System.IO;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void PortPlacementRoundTrip()
        {
            using (var fixture = new Fixture("ports.lua"))
            {
                fixture.Open();
                string path = fixture.Template.ParametersPath;
                string json = File.ReadAllText(path).Replace("200", "800").Replace("400", "1200")
                    .Replace("\"ports\": []", "\"ports\": [{\"name\":\"Control\",\"text\":\"Управление\"}]");
                const string enumParameters = "{\"name\":\"Connector\",\"type\":\"CoreEnum\",\"coreEnumType\":\"PipeConnectorType\",\"default\":\"Flange\"},"
                    + "{\"name\":\"ThreadSize\",\"type\":\"CoreEnum\",\"coreEnumType\":\"PipeThreadSize\",\"default\":\"D0_50\"},";
                json = json.Replace("{ \"name\": \"Width\"", enumParameters + "{ \"name\": \"Width\"");
                File.WriteAllText(path, json);
                var document = fixture.Open();
                string script = fixture.Template.Script;
                var fields = document.GetPortFields(script, "Control", out var error);
                Check(fields != null, error ?? "Missing port fields.");
                fields[0] = "=Dimensions.Width / 2";
                fields[2] = "500 / 2";
                fields[3] = "1";
                fields[5] = "0";
                fields[6] = "0";
                fields[8] = "-1";

                var change = document.PreparePortPlacement(script, "Control", fields, out error);
                Check(change != null, error ?? "Placement was not saved.");
                Check(change.Text.StartsWith(script) && change.Text.Contains("GetPort(\"Control\"):SetPlacement")
                    && change.Text.Contains("Point3D((bodyWidth / 2)")
                    && change.Text.Contains("Vector3D(1, 0, 0), Vector3D(0, 0, -1)"), "Lua changed the source or swapped X and Z.");
                document = fixture.SaveScriptAndReopen(script, change.Text);
                var defaultPlacement = document.GetPortPreview("Control");
                Number(400, defaultPlacement[0], "Default X");
                Number(250, defaultPlacement[2], "Default Z");
                Number(1, defaultPlacement[3], "Arrow points along world +X");
                Check(document.TrySetTrials(Trial(1000), out error), error ?? "Valid trial failed.");
                Number(500, document.GetPortPreview("Control")[0], "Trial X");
                Number(1, document.GetPortPreview("Control")[3], "Trial direction");
                Check(File.ReadAllText(path) == json && File.ReadAllText(fixture.Template.ScriptPath) == change.Text,
                    "Trial or placement altered the JSON or wrote trial data to Lua.");

                string placed = fixture.Template.Script;
                fields = document.GetPortFields(placed, "Control", out error);
                Check(fields != null && fields[0].Contains("/ 2"), error ?? "Reopening lost the formula.");
                fields[1] = "20";
                var second = document.PreparePortPlacement(placed, "Control", fields, out error);
                Check(second != null && fixture.Parser.Analyze(second.Text).PortPlacements.Length == 1
                    && second.Text.StartsWith(script), error ?? "Second apply duplicated or replaced unrelated Lua.");
                fields[6] = "1";
                fields[8] = "0";
                Check(document.PreparePortPlacement(placed, "Control", fields, out _) == null, "Parallel axes were accepted.");
                Check(document.HasPortReference(placed, "Control"), "Renaming a placed port would leave its Lua call behind.");

                var connection = CheckPipeRoundTrip(fixture, document, placed, json);
                CheckPortReferenceEdits(fixture, connection.Document, script, connection.Source, connection.Branch);
                CheckOpaquePortReferences(fixture, connection.Document, script, fields);
            }
        }

        private static (LuaConstructionDocument Document, string Source, string Branch) CheckPipeRoundTrip(
            Fixture fixture, LuaConstructionDocument document, string placed, string json)
        {
            string path = fixture.Template.ParametersPath;
            var flange = document.PreparePipeConnection(placed, "Control", "Flange", "50", out var error);
            Check(flange != null && flange.Text.Contains("SetPipeParameters(PipeConnectorType.Flange, 50)")
                && flange.Text.Contains("SetPlacement"), error ?? "Numeric DN or existing placement was lost.");
            document = fixture.SaveScriptAndReopen(placed, flange.Text);
            var readFlange = document.ReadPipeConnection(flange.Text, "Control", out error);
            Check(error == null && readFlange.Type == "Flange" && readFlange.Diameter == "50", "Flanged pipe did not round-trip.");
            var bound = document.PreparePipeConnection(flange.Text, "Control", "Flange", "=Dimensions.Width", out error);
            Check(bound != null && bound.Text.Contains("SetPipeParameters(PipeConnectorType.Flange, (bodyWidth))"), error ?? "DN did not reuse the existing style parameter.");
            var thread = document.PreparePipeConnection(flange.Text, "Control", "Thread", "D0_50", out error);
            Check(thread != null && thread.Text.Contains("SetPipeParameters(PipeConnectorType.Thread, PipeThreadSize.D0_50)")
                && fixture.Parser.Analyze(thread.Text).PipeConnections.Length == 1, error ?? "Thread type was not saved as Enum.");
            Check(document.PreparePipeConnection(flange.Text, "Control", "Flange", "0", out _) == null
                && document.PreparePipeConnection(flange.Text, "Control", "Thread", "50", out _) == null, "Invalid DN or thread value accepted.");
            var renamed = document.RenamePortPlacement(flange.Text, "Control", "Control2", out error);
            Check(renamed != null && fixture.Parser.Analyze(renamed).PipeConnections.Single().Name == "Control2",
                error ?? "Rename left the pipe connection pointing at the old name.");

            string connectorBinding = document.PipeEnumOptions("PipeConnectorType").Single().Value;
            string threadBinding = document.PipeEnumOptions("PipeThreadSize").Single().Value;
            var fixedWithBoundThread = document.PreparePipeConnection(flange.Text, "Control", "Thread", null, threadBinding, out error);
            Check(fixedWithBoundThread != null && fixedWithBoundThread.Text.Contains("PipeConnectorType.Thread, " + threadBinding.Substring(1)),
                error ?? "Fixed connector did not accept a bound thread parameter.");
            Check(document.PreparePipeConnection(flange.Text, "Control", connectorBinding, "50", null, out _) == null &&
                document.PreparePipeConnection(flange.Text, "Control", connectorBinding, null, threadBinding, out _) == null &&
                document.PreparePipeConnection(flange.Text, "Control", threadBinding, "50", "D0_50", out _) == null,
                "Bound connector accepted a missing branch or an incompatible CoreEnum.");
            var boundConnector = document.PreparePipeConnection(flange.Text, "Control", connectorBinding, "50", threadBinding, out error);
            string expectedBranch = $"({connectorBinding.Substring(1)} == PipeConnectorType.Thread and {threadBinding.Substring(1)} or 50)";
            Check(boundConnector != null && boundConnector.Text.Contains(expectedBranch) &&
                boundConnector.Text.Contains("SetPlacement"), error ?? "Bound connector/type lost one diameter branch or placement.");
            document = fixture.SaveScriptAndReopen(flange.Text, boundConnector.Text);
            var binding = document.ReadPipeConnection(boundConnector.Text, "Control", out error);
            Check(error == null && binding.Type == connectorBinding && binding.Diameter == "50" && binding.Thread == threadBinding &&
                File.ReadAllText(path) == json, "CoreEnum round-trip altered style JSON or lost the selected values.");
            var boundRename = document.RenamePortPlacement(boundConnector.Text, "Control", "Control2", out error);
            Check(boundRename != null && fixture.Parser.Analyze(boundRename).PipeConnections.Single().Name == "Control2",
                error ?? "Binding-based connection no longer follows port renames.");
            return (document, boundConnector.Text, expectedBranch);
        }

        private static void CheckPortReferenceEdits(Fixture fixture, LuaConstructionDocument document,
            string script, string connected, string expectedBranch)
        {
            string changedCategory = document.EditPortDeclaration(connected, "Control", "Control", true, out var error);
            Check(changedCategory != null && changedCategory.Contains("GetPort(\"Control\"):SetPlacement")
                && !changedCategory.Contains("SetPipeParameters") && changedCategory.StartsWith(script),
                error ?? "Changing category removed placement or left a pipe connection.");
            string renamedAndChanged = document.EditPortDeclaration(connected, "Control", "Wire", true, out error);
            Check(renamedAndChanged != null && fixture.Parser.Analyze(renamedAndChanged).PortPlacements.Single().Name == "Wire"
                && !renamedAndChanged.Contains("SetPipeParameters"),
                error ?? "Changing category and name together failed to preserve placement.");

            var reassigned = document.ReassignPortPlacement(connected, "Control", "Wire", out error, PipeReassignment.Remove);
            Check(reassigned != null && fixture.Parser.Analyze(reassigned.Text).PortPlacements.Single().Name == "Wire"
                && !reassigned.Text.Contains("SetPipeParameters") && reassigned.Text.StartsWith(script),
                error ?? "Reassigning to an electrical port left a pipe connection or changed unrelated Lua.");

            var transferred = document.ReassignPortPlacement(connected, "Control", "Spare", out error, PipeReassignment.Transfer);
            var transferAnalysis = transferred != null ? fixture.Parser.Analyze(transferred.Text) : null;
            Check(transferAnalysis?.PortPlacements.Single().Name == "Spare" &&
                transferAnalysis.PipeConnections.Single().Name == "Spare" && transferred.Text.Contains(expectedBranch),
                error ?? "Reassignment did not transfer both placement and the intact CoreEnum bindings.");

            string withAnotherPipe = connected + "\nStyle.GetPort(\"Other\"):SetPipeParameters(PipeConnectorType.Flange, 40)\n";
            document.Refresh(withAnotherPipe, fixture.Parser.Analyze(withAnotherPipe));
            Check(document.ReassignPortPlacement(withAnotherPipe, "Control", "Other", out _, PipeReassignment.Transfer) == null,
                "Reassignment allowed overwriting a target's existing connection.");
            var removed = document.PreparePortRemoval(withAnotherPipe, "Control", out error);
            Check(removed != null && !removed.Text.Contains("GetPort(\"Control\")") &&
                removed.Text.Contains("GetPort(\"Other\"):SetPipeParameters") && removed.Text.StartsWith(script),
                error ?? "Removing a port did not clear its Lua calls or touched a different port.");
        }

        private static void CheckOpaquePortReferences(Fixture fixture, LuaConstructionDocument document, string script, string[] fields)
        {
            string alias = script + "\nlocal control = Style.GetPort(\"Control\")\n";
            document.Refresh(alias, fixture.Parser.Analyze(alias));
            Check(document.PreparePortPlacement(alias, "Control", fields, out _) == null,
                "Existing alias use was not protected from a competing placement.");
            foreach (string reference in new[] {
                "local api = Style; local ports = api; local p = ports.GetPort(\"Control\"); p:SetAnchor(axis)",
                "local api, dummy = Style, nil; local p = api.GetPort(\"Control\")",
                "local api; api = Style; local p = api.GetPort(\"Control\")",
                "local p = _ENV.Style.GetPort(\"Control\")",
                "local api = _G[\"Style\"]; local p = api.GetPort(\"Control\")",
                "local member = \"GetPort\"; local p = Style[member](\"Control\")"
            })
            {
                string opaque = script + "\n" + reference + "\n";
                document.Refresh(opaque, fixture.Parser.Analyze(opaque));
                Check(document.HasPortReference(opaque, "Control") && !document.HasPortReference(opaque, "Other")
                    && document.RenamePortPlacement(opaque, "Control", "Wire", out _) == null,
                    "A namespace alias or computed port member allowed an unsafe declaration edit.");
            }
            foreach (string reference in new[] {
                "configurePorts(Style)", "portApi = Style; local p = _ENV.portApi.GetPort(\"Control\")",
                "local env = _ENV; local p = env.Style.GetPort(\"Control\")"
            })
            {
                string escape = script + "\n" + reference + "\n";
                document.Refresh(escape, fixture.Parser.Analyze(escape));
                Check(document.HasPortReference(escape, "Control") && document.HasPortReference(escape, "Other"),
                    "Escaping Style or the global environment did not protect unknown port names.");
            }
        }
    }
}
