using System;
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
                Check(LuaGeometryPublicationCheck.Warning(parser.Analyze(body + "Style.SetDetailedGeometry(ModelGeometry():AddSolid(body))")) == null,
                    "The documented chained publication was flagged.");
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
    }
}
