using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void EllipticalCylinderRoundTrip()
        {
            using (var fixture = new Fixture("transforms.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                const string ellipse = LuaPrimitiveSignatures.EllipticalCylinderOperation;
                const string circle = LuaPrimitiveSignatures.CylinderOperation;
                var invalid = document.PrepareEdit(new ConstructionEditRequest(original, ellipse, null,
                    new[] { 40d, 0, 120, 0, 0, 0 }, new StyleParameterOption[6]), out _);
                Check(invalid == null && document.IsCurrent(original), "Invalid semi-axis was accepted.");
                var created = document.PrepareEdit(new ConstructionEditRequest(original, ellipse, null,
                    new[] { 40d, 20, 120, 0, 0, 10 }, new StyleParameterOption[6]), out var error);
                Check(created != null, error ?? "Elliptical cylinder creation failed.");
                Check(created.Text.Contains("CreateRightEllipticalCylinder(40, 20, 120, Placement3D(Point3D(0, 0, 10)") &&
                    created.Text.Contains("geometry:AddSolid(cylinder_1)") && created.Text.Contains("local unrelated = 17"),
                    "Wrong ellipse STDL signature or publication.");
                document = fixture.SaveScriptAndReopen(original, created.Text);
                var id = Id(document, created.Name);
                Check(Shape(document, created.Name).Values.SequenceEqual(new[] { 40d, 20, 120, 0, 0, 10 }), "Ellipse dimensions changed on reopening.");
                var round = document.PrepareCylinderBaseChange(created.Text, id, circle, out error);
                Check(round != null && round.Text.Contains("CreateRightCircularCylinder(40, 120, Placement3D(Point3D(0, 0, 10)"),
                    error ?? "Could not return to circle, retaining X radius.");
                document.Accept(round);
                Check(Id(document, created.Name) == id, "Changing the base changed the cylinder's identity.");
                var expanded = document.PrepareCylinderBaseChange(round.Text, id, ellipse, out error);
                Check(expanded != null && expanded.Text.Contains("CreateRightEllipticalCylinder(40, 40, 120"),
                    error ?? "Circle radius was not inherited by both semi-axes.");
                document.Accept(expanded);
                Check(Id(document, created.Name) == id && document.ResultBodies.Count() == 2, "Changing the base lost a solid or identity.");

                // A saved formula, explicit placement and chained rotation must
                // survive changing the constructor, not be flattened to numbers.
                var source = expanded.Text.Replace("CreateRightEllipticalCylinder(40, 40, 120", "CreateRightCircularCylinder(40, 120");
                source = source.Replace("Placement3D(Point3D(0, 0, 10), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))", "Placement3D(Point3D(0, 0, 10), Vector3D(0, 0, 1), Vector3D(1, 0, 0))):Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 1, 0)), math.rad(90))");
                document = fixture.SaveScriptAndReopen(created.Text, source);
                id = Id(document, "cylinder_1");
                var beforeFormula = document.PrepareEdit(new ConstructionEditRequest(source, circle, id,
                    new[] { 40d, 120, 0, 0, 10 }, new StyleParameterOption[5], new[] { "Width/5", null, null, null, null }), out error);
                Check(beforeFormula != null, error ?? "Could not bind circle radius formula.");
                document.Accept(beforeFormula);
                var converted = document.PrepareCylinderBaseChange(beforeFormula.Text, id, ellipse, out error);
                Check(converted != null && converted.Text.Contains(":Rotate("), error ?? "Conversion lost the inline transform.");
                document.Accept(converted);
                Check(document.TrySetTrials(Trial(300), out error), error ?? "Trial failed after base conversion.");
                var result = document.ResultBodies.Single(body => body.Shape.Operation == ellipse).Shape;
                Number(60, result.Values[0], "Inherited formula X");
                Number(60, result.Values[1], "Inherited formula Y");
                Number(120, result.Values[2], "Preserved height");
                Check(result.Steps.Count == 1, "Conversion changed the transform chain.");

                var withComment = created.Text.Replace("40, 20, 120", "40, -- keep this argument comment\n 20, 120");
                document = fixture.SaveScriptAndReopen(source, withComment);
                var rejected = document.PrepareCylinderBaseChange(withComment, Id(document, created.Name), circle, out _);
                Check(rejected == null && document.IsCurrent(withComment), "Base conversion discarded an argument comment.");

                CheckCylinderConstructorShadows(fixture, document);
            }
        }

        private static void CheckCylinderConstructorShadows(Fixture fixture, LuaConstructionDocument document)
        {
            const string ellipse = LuaPrimitiveSignatures.EllipticalCylinderOperation;
            const string circle = LuaPrimitiveSignatures.CylinderOperation;
            // A custom global constructor must not be mistaken for STDL
            // during conversion, even if the numeric shape would round-trip.
            string prefix = "local cylinder_1 = CreateRightCircularCylinder(40, 120)\n"
                + "local g = ModelGeometry()\ng:AddSolid(cylinder_1)\nStyle.SetDetailedGeometry(g)\n";
            foreach (string shadow in new[] {
                "function CreateRightEllipticalCylinder(rx, ry, h) return CreateBlock(rx, ry, h) end",
                "_G.CreateRightEllipticalCylinder = function(rx, ry, h) return CreateBlock(rx, ry, h) end",
                "do CreateRightEllipticalCylinder = function(rx, ry, h) return CreateBlock(rx, ry, h) end end",
                "function _G.CreateRightEllipticalCylinder(rx, ry, h) return CreateBlock(rx, ry, h) end",
                "if true then _ENV['CreateRightEllipticalCylinder'] = function(rx, ry, h) return CreateBlock(rx, ry, h) end end",
                "rawset(_G, \"CreateRightEllipticalCylinder\", function(rx, ry, h) return CreateBlock(rx, ry, h) end)",
                "rawset((_G), \"CreateRightEllipticalCylinder\", function(rx, ry, h) return CreateBlock(rx, ry, h) end)"
            })
            {
                var protectedSource = shadow + "\n" + prefix;
                document.Refresh(protectedSource, fixture.Parser.Analyze(protectedSource));
                Check(document.IsCurrent(protectedSource) && document.ResultBodies.Count() == 1, "The original circular cylinder became unavailable: " + shadow);
                var rejected = document.PrepareCylinderBaseChange(protectedSource, Id(document, "cylinder_1"), ellipse, out _);
                Check(rejected == null && document.IsCurrent(protectedSource), "Conversion accepted a reassigned global constructor: " + shadow);
            }
            string reverse = "_G.CreateRightCircularCylinder = function(r, h) return CreateBlock(r, r, h) end\n"
                + prefix.Replace("CreateRightCircularCylinder(40, 120)", "CreateRightEllipticalCylinder(40, 20, 120)");
            document.Refresh(reverse, fixture.Parser.Analyze(reverse));
            Check(document.IsCurrent(reverse) && document.PrepareCylinderBaseChange(reverse, Id(document, "cylinder_1"), circle, out _) == null,
                "Reverse conversion accepted a reassigned circular constructor.");

            string environment = "local _ENV = setmetatable({}, {__index = _G})\n" + prefix;
            Check(fixture.Parser.Analyze(environment).VisualizationDiagnostic != null,
                "A local environment shadow was treated as the built-in cylinder.");
            foreach (string unknown in new[] {
                "_G['CreateRight' .. 'EllipticalCylinder'] = function(rx, ry, h) return CreateBlock(rx, ry, h) end",
                "rawset(_G, 'CreateRight' .. 'EllipticalCylinder', function(rx, ry, h) return CreateBlock(rx, ry, h) end)",
                "local env = _G; env.CreateRightEllipticalCylinder = function(rx, ry, h) return CreateBlock(rx, ry, h) end"
            })
                Check(fixture.Parser.Analyze(unknown + "\n" + prefix).VisualizationDiagnostic != null,
                    "An ambiguous change to the global environment was treated as safe STDL: " + unknown);

            var unrelated = "do local _G = {}; _G.CreateRightEllipticalCylinder = function() end end\n" + prefix;
            document.Refresh(unrelated, fixture.Parser.Analyze(unrelated));
            Check(document.PrepareCylinderBaseChange(unrelated, Id(document, "cylinder_1"), ellipse, out _) != null,
                "An unrelated local table blocked the built-in constructor.");
        }
    }
}
