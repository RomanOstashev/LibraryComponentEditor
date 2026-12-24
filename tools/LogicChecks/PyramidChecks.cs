using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void PyramidRoundTrip()
        {
            using (var fixture = new Fixture("transforms.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                const string operation = LuaPrimitiveSignatures.PyramidOperation;
                var bindings = new StyleParameterOption[6];
                foreach (var values in new[] { new[] { 0d, 80, 120, 0, 0, 0 }, new[] { 120d, -80, 120, 0, 0, 0 }, new[] { 120d, 80, 0, 0, 0, 0 } })
                {
                    var invalid = document.PrepareEdit(new ConstructionEditRequest(original, operation, null, values, bindings), out _);
                    Check(invalid == null && document.IsCurrent(original), "Invalid pyramid changed the model.");
                }

                var created = document.PrepareEdit(new ConstructionEditRequest(original, operation, null,
                    new[] { 120d, 80, 120, 0, 0, 0 }, bindings), out var error);
                Check(created != null, error ?? "Pyramid creation failed.");
                Check(created.Name == "pyramid_1" && created.Text.Contains("CreateRectangularPyramid(120, 80, 120)") &&
                    created.Text.Contains("geometry:AddSolid(pyramid_1)") && created.Text.Contains("local unrelated = 17"),
                    "Pyramid did not preserve the publication or use the default placement.");
                document.Accept(created);
                var edited = document.PrepareEdit(new ConstructionEditRequest(created.Text, operation, Id(document, created.Name),
                    new[] { 120d, 80, 120, 0, 0, 20 }, bindings, new[] { null, null, "Width*0.6", null, null, null }), out error);
                Check(edited != null, error ?? "Pyramid placement or height formula failed.");
                Check(edited.Text.Contains("Placement3D(Point3D(0, 0, 20), Vector3D(0, 0, 1), Vector3D(1, 0, 0))"),
                    "Pyramid lost its base placement.");
                document = fixture.SaveScriptAndReopen(original, edited.Text);
                var pyramid = Shape(document, created.Name);
                Check(pyramid.Operation == operation && pyramid.Values.SequenceEqual(new[] { 120d, 80, 120, 0, 0, 20 }),
                    "Reopening changed the pyramid dimensions or base.");
                Check(document.TrySetTrials(Trial(300), out error), error ?? "Pyramid trial failed.");
                Number(180, Shape(document, created.Name).Values[2], "Trial height");
                Number(120, Shape(document, created.Name).Values[0], "Unchanged width");
                Number(80, Shape(document, created.Name).Values[1], "Unchanged depth");
                Number(20, Shape(document, created.Name).Values[5], "Unchanged base");
                Check(document.TrySetTrials(null, out _), "Pyramid trial reset failed.");
                Number(120, Shape(document, created.Name).Values[2], "Default height");

                var rotated = Derive(document, edited.Text, created.Name, LuaPrimitiveSignatures.RotateOperation, 0, 0, 0, 0, 1, 0, 90);
                document = fixture.SaveScriptAndReopen(edited.Text, rotated.Text);
                pyramid = Shape(document, rotated.Name);
                Number(120, pyramid.Values[2], "Reopened rotated pyramid height");
                Number(90, pyramid.Steps.Single().Values[6], "Rotation angle");
                Check(document.ResultBodies.Count() == 2 && rotated.Text.Contains("local unrelated = 17"),
                    "Rotation altered unrelated Lua or created a duplicate body.");

                CheckPyramidConstructorShadows(fixture, document);
            }
        }
        private static void CheckPyramidConstructorShadows(Fixture fixture, LuaConstructionDocument document)
        {
            const string operation = LuaPrimitiveSignatures.PyramidOperation;
            const string publish = "\nlocal g = ModelGeometry()\ng:AddSolid(p)\nStyle.SetDetailedGeometry(g)";
            const string primitive = "local p = CreateRectangularPyramid(120, 80, 120)";
            foreach (string shadow in new[] {
                "_G.CreateRectangularPyramid = function(w, d, h) return CreateBlock(w, d, h) end",
                "do CreateRectangularPyramid = function(w, d, h) return CreateBlock(w, d, h) end end",
                "rawset(_G, 'CreateRectangularPyramid', function(w, d, h) return CreateBlock(w, d, h) end)",
                "local env = _G; env.CreateRectangularPyramid = function(w, d, h) return CreateBlock(w, d, h) end",
                "local function replace() CreateRectangularPyramid = CreateBlock end\nreplace()",
                "local function replace() _G.CreateRectangularPyramid = CreateBlock end\nlocal alias = replace; alias()",
                "local replace = function() rawset(_G, 'CreateRectangularPyramid', CreateBlock) end; replace()",
                "(function() CreateRectangularPyramid = CreateBlock end)()",
                "function replace() CreateRectangularPyramid = CreateBlock end; replace()"
            })
                Check(fixture.Parser.Analyze(shadow + "\n" + primitive + publish).VisualizationDiagnostic != null,
                    "A shadowed pyramid constructor produced a misleading STDL preview: " + shadow);

            foreach (string harmless in new[] {
                "do local _G = {}; _G.CreateRectangularPyramid = function() end end",
                "local function unused() CreateRectangularPyramid = CreateBlock end",
                "local function replace() local CreateRectangularPyramid = CreateBlock end; replace()"
            })
            {
                string benign = harmless + "\n" + primitive + publish;
                document.Refresh(benign, fixture.Parser.Analyze(benign));
                Check(Shape(document, "p").Operation == operation, "Unexecuted or local write blocked the built-in pyramid: " + harmless);
            }
        }
    }
}
