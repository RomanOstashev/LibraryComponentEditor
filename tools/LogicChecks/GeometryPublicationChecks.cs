using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void GeometryPublicationWarnings()
        {
            using (var parser = new LuaDiagnostics())
            {
                // Reproduces the structure of the reported RST: two bodies and two ports,
                // including a parameter-backed pipe connector but no Style publication call.
                const string missing = @"-- LCE: RengaObjectType=Equipment
local dm_cube_length = Style.GetParameterValues()[""dm_cube""][""length""]
local dm_cube_width = Style.GetParameterValues()[""dm_cube""][""width""]
local dm_cube_height = Style.GetParameterValues()[""dm_cube""][""height""]
local dm_cylinder_radius = Style.GetParameterValues()[""dm_cylinder""][""radius""]
local dm_cylinder_height = Style.GetParameterValues()[""dm_cylinder""][""height""]
local block_1 = CreateBlock((dm_cube_length*2), dm_cube_width, dm_cube_height)
local cylinder_1 = CreateRightCircularCylinder((dm_cylinder_radius/2), (dm_cylinder_height*2)):Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(1, 0, 0)), math.rad(30)):Shift(0, (dm_cube_width*3), 0)
local detailedGeometry = ModelGeometry()
detailedGeometry:AddSolid(block_1)
detailedGeometry:AddSolid(cylinder_1)
Style.GetPort(""my_port_asd""):SetPlacement(Placement3D(Point3D(0, 200, 173.205), Vector3D(0, -0.5, 0.86602540378443871), Vector3D(1, 0, 0)))
Style.GetPort(""my_port(1)""):SetPlacement(Placement3D(Point3D(100, 0, 50), Vector3D(1, 0, 0), Vector3D(0, 1, 0)))
Style.GetPort(""my_port_asd""):SetPipeParameters(Style.GetParameterValues()[""pr_ports""][""cn_type""], (Style.GetParameterValues()[""pr_ports""][""cn_type""] == PipeConnectorType.Thread and PipeThreadSize.D1_0 or 50))
";
                string published = missing + "Style.SetDetailedGeometry(detailedGeometry)\n";
                var missingAnalysis = parser.Analyze(missing);
                Check(missingAnalysis.Diagnostic == null && LuaGeometryPublicationCheck.Warning(missingAnalysis)?.Contains("Style.SetDetailedGeometry") == true,
                    "Reported unpublished geometry was not diagnosed.");
                Check(LuaGeometryPublicationCheck.Warning(parser.Analyze(published)) == null,
                    "Correctly published geometry was flagged.");
                const string body = "local body = CreateBlock(100, 100, 100)\n";
                const string bucket = "local geometry = ModelGeometry()\n";
                Check(LuaGeometryPublicationCheck.Warning(parser.Analyze(body + bucket + "Style.SetDetailedGeometry(geometry)"))?.Contains("пустую") == true,
                    "Empty detailed geometry was not diagnosed.");
                Check(LuaGeometryPublicationCheck.Warning(parser.Analyze(body + "-- Style.SetDetailedGeometry(geometry)")) != null,
                    "A commented-out publication hid the warning.");
                var chained = parser.Analyze(body + "Style.SetDetailedGeometry(ModelGeometry():AddSolid(body))");
                Check(chained.Diagnostic == null && chained.VisualizationDiagnostic != null &&
                    LuaGeometryPublicationCheck.Warning(chained)?.Contains("Состав опубликованных тел неизвестен") == true &&
                    LuaGeometryPublicationCheck.Warning(chained)?.Contains("не ошибка RstBuilder") == true,
                    "The documented chained publication was not distinguished from a missing publication or a syntax error.");
                Check(LuaGeometryPublicationCheck.Warning(parser.Analyze(body + bucket + "geometry:AddSolid(body)\nlocal publish = Style.SetDetailedGeometry\npublish(geometry)")) == null,
                    "Opaque publication through an alias was flagged as absent.");
                Check(LuaGeometryPublicationCheck.Warning(parser.Analyze("-- empty template")) == null,
                    "An intentionally empty template was flagged.");
            }

            // The common graphical-edit chain must not lose the publication.
            using (var fixture = new Fixture("transforms.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                CheckUnresolvedPublication(fixture, document, original);
                var cylinder = document.PrepareEdit(new ConstructionEditRequest(original,
                    LuaPrimitiveSignatures.CylinderOperation, null, new double[] { 50, 200, 0, 0, 0 },
                    new StyleParameterOption[5]), out var error);
                Check(cylinder != null, error ?? "Cylinder creation failed.");
                document.Accept(cylinder);
                var rotate = Derive(document, cylinder.Text, cylinder.Name, LuaPrimitiveSignatures.RotateOperation,
                    0, 0, 0, 1, 0, 0, 30);
                var shift = Derive(document, rotate.Text, rotate.Name, LuaPrimitiveSignatures.ShiftOperation, 0, 300, 0);
                foreach (string updated in new[] { cylinder.Text, rotate.Text, shift.Text })
                    Check(fixture.Parser.Analyze(updated).PublishedSolids?.Length == 2,
                        "Creation/rotation/shift lost published geometry.");
                var removed = document.PrepareCascadeRemoval(shift.Text, Id(document, shift.Name), out error);
                Check(removed != null && fixture.Parser.Analyze(removed.Text).PublishedSolids?.Length > 0,
                    error ?? "Removal lost published geometry.");
            }
        }
        private static void CheckUnresolvedPublication(Fixture fixture, LuaConstructionDocument document, string original)
        {
            const string bodies = @"local a = CreateBlock(100, 100, 100)
local b = CreateBlock(100, 100, 100):Shift(50, 0, 0)
";
            const string publish = @"
local g = ModelGeometry()
g:AddSolid(u)
Style.SetDetailedGeometry(g)
";
            foreach (string operation in new[] { "Unite", "Subtract", "Intersect" })
                foreach (string declaration in new[] {
                    $"local merge = {operation}\nlocal u = merge(a, b)",
                    $"local merge = _G.{operation}\nlocal u = merge(a, b)",
                    $"local functions = {{merge = {operation}}}\nlocal u = functions.merge(a, b)",
                    $"local function merge(x, y) return {operation}(x, y) end\nlocal u = merge(a, b)"
                })
                    CheckBlockedPublication(fixture, document, original, bodies + declaration + publish);

            foreach (string unresolved in new[] {
                "Style.SetDetailedGeometry(unknown)",
                "_G.Style.SetDetailedGeometry(unknown)",
                "Style['SetDetailedGeometry'](unknown)",
                "local g = ModelGeometry()\ng:AddSolid(unknown)",
                "local g = ModelGeometry()\nopaqueFunction()\ng:AddSolid(a)",
                "local g = ModelGeometry()\ng:AddSolid(a)\nStyle.SetDetailedGeometry(g)\nStyle.SetDetailedGeometry(unknown)",
                "local g = ModelGeometry()\ng:AddSolid(a)\nStyle.SetDetailedGeometry(g)\ng:AddSolid(unknown)",
                "local g = ModelGeometry()\nlocal g = g:AddSolid(unknown)",
                "local g = ModelGeometry()\ndo local g = {}; g.AddSolid = function(self, x) return x end; g:AddSolid(123) end\ng:AddSolid(unknown)",
                "do local Style = {SetDetailedGeometry = function(x) return x end}; Style.SetDetailedGeometry(123) end\nStyle.SetDetailedGeometry(unknown)",
                "local Subtract = function(x, y) return x end\nlocal u = Subtract(a, b)" + publish
            })
                CheckBlockedPublication(fixture, document, original, bodies + unresolved);

            // The last explicitly resolved independent publication can recover
            // after unrelated opaque code or an abandoned unknown geometry.
            const string known = @"local c = CreateBlock(20, 20, 20)
local valid = ModelGeometry()
valid:AddSolid(c)
Style.SetDetailedGeometry(valid)
";
            foreach (string prefix in new[] {
                bodies + "opaqueFunction()\n",
                bodies + "local g = ModelGeometry()\ng:AddSolid(unknown)\n",
                bodies + "Style.SetDetailedGeometry(unknown)\n"
            })
            {
                string source = prefix + known;
                var analysis = fixture.Parser.Analyze(source);
                document.Refresh(source, analysis);
                Check(analysis.Diagnostic == null && analysis.VisualizationDiagnostic == null &&
                    document.IsCurrent(source) && document.ResultBodies.Count() == 1 &&
                    document.Model.ResultSolids.Single().Name == "c", "An independent known publication was hidden.");
            }

            // Same-spelled lexical locals and explicit rebindings are not
            // calls on the STDL environment or the known geometry object.
            string cut = bodies + @"local c = Subtract(a, b)
local g = ModelGeometry()
g:AddSolid(c)
Style.SetDetailedGeometry(g)
";
            foreach (string unrelated in new[] {
                "do local Style = {SetDetailedGeometry = function(x) return x end}; Style.SetDetailedGeometry(123) end",
                "do local g = {AddSolid = function(self, x) return x end}; g:AddSolid(123) end",
                "do local Subtract = function(x, y) return x-y end; local d = Subtract(2, 1) end",
                "do local _G = {Style = {SetDetailedGeometry = function(x) return x end}}; _G.Style.SetDetailedGeometry(123) end",
                "do local ModelGeometry = function() return {AddSolid = function(self, x) return x end} end; ModelGeometry():AddSolid(123) end",
                "local g = {AddSolid = function(self, x) return x end}; g:AddSolid(123)",
                "g = {AddSolid = function(self, x) return x end}; g:AddSolid(123)",
                "do g = {AddSolid = function(self, x) return x end}; g:AddSolid(123) end"
            })
            {
                string source = cut + unrelated;
                var analysis = fixture.Parser.Analyze(source);
                document.Refresh(source, analysis);
                Check(analysis.Diagnostic == null && analysis.VisualizationDiagnostic == null && document.IsCurrent(source) &&
                    document.ResultBodies.Count() == 1 && document.Model.ResultSolids.Single().Name == "c" &&
                    Shape(document, "c").Operation == LuaPrimitiveSignatures.SubtractOperation &&
                    document.Model.GetNode(Id(document, "c")).Inputs.Select(input => document.Model.GetNode(input.NodeId).LuaName)
                        .SequenceEqual(new[] { "a", "b" }),
                    "A shadowed or rebound utility object hid the known publication: " + unrelated);
            }

            // Bare primitives and a known AddSolid without a publication are
            // legitimate partial visual previews; warn of missing RST geometry
            // separately instead of mistaking them for an unresolved attempt.
            foreach (string source in new[] {
                bodies,
                bodies + "local g = ModelGeometry()\ng:AddSolid(a)",
                bodies + "local function unused() Style.SetDetailedGeometry(unknown) end"
            })
            {
                var analysis = fixture.Parser.Analyze(source);
                document.Refresh(source, analysis);
                Check(analysis.Diagnostic == null && analysis.VisualizationDiagnostic == null &&
                    document.IsCurrent(source) && document.ResultBodies.Count() == 2 &&
                    LuaGeometryPublicationCheck.Warning(analysis)?.Contains("нет вызова Style.SetDetailedGeometry") == true,
                    "A partial preview without a publication attempt was incorrectly disabled.");
            }

            document.Refresh(original, fixture.Parser.Analyze(original));
            Check(document.IsCurrent(original), "The original supported publication did not recover.");
        }

        private static void CheckBlockedPublication(Fixture fixture, LuaConstructionDocument document, string original, string source)
        {
            document.Refresh(original, fixture.Parser.Analyze(original));
            var previous = document.Model.ResultSolids.First().Id;
            var analysis = fixture.Parser.Analyze(source);
            Check(analysis.Diagnostic == null && fixture.Parser.Check(source) == null &&
                analysis.VisualizationDiagnostic?.Contains("Состав опубликованных тел неизвестен") == true,
                "A valid but unresolved publication did not produce a visual-only diagnostic: " + source);
            document.Refresh(source, analysis);
            Check(document.IsVisualizationBlocked(source) && !document.IsCurrent(source) &&
                !document.ResultBodies.Any() && !document.CanRemove(source, previous),
                "Unresolved publication left stale editable geometry.");
        }
    }
}
