using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void ConeRoundTrip()
        {
            using (var fixture = new Fixture("transforms.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                const string operation = LuaPrimitiveSignatures.ConeOperation;
                var bindings = new StyleParameterOption[5];
                foreach (var values in new[] { new[] { 0d, 120, 0, 0, 0 }, new[] { 30d, -120, 0, 0, 0 } })
                {
                    var invalid = document.PrepareEdit(new ConstructionEditRequest(original, operation, null, values, bindings), out _);
                    Check(invalid == null && document.IsCurrent(original), "Invalid cone changed the model.");
                }

                var created = document.PrepareEdit(new ConstructionEditRequest(original, operation, null,
                    new[] { 30d, 120, 0, 0, 0 }, bindings), out var error);
                Check(created != null, error ?? "Cone creation failed.");
                Check(created.Name == "cone_1" && created.Text.Contains("CreateRightCircularCone(30, 120)") &&
                    created.Text.Contains("geometry:AddSolid(cone_1)") && created.Text.Contains("local unrelated = 17"),
                    "Cone did not preserve the publication or use the default placement.");
                document.Accept(created);
                var edited = document.PrepareEdit(new ConstructionEditRequest(created.Text, operation, Id(document, created.Name),
                    new[] { 30d, 120, 0, 0, 20 }, bindings, new[] { null, "Width*0.6", null, null, null }), out error);
                Check(edited != null, error ?? "Cone placement or height formula failed.");
                Check(edited.Text.Contains("Placement3D(Point3D(0, 0, 20), Vector3D(0, 0, 1), Vector3D(1, 0, 0))"),
                    "Cone lost its base placement.");
                document = fixture.SaveScriptAndReopen(original, edited.Text);
                var cone = Shape(document, created.Name);
                Check(cone.Operation == operation && cone.Values.SequenceEqual(new[] { 30d, 120, 0, 0, 20 }),
                    "Reopening changed the cone dimensions or base.");
                Check(document.TrySetTrials(Trial(300), out error), error ?? "Cone trial failed.");
                Number(180, Shape(document, created.Name).Values[1], "Trial height");
                Number(20, Shape(document, created.Name).Values[4], "Unchanged base");
                Check(document.TrySetTrials(null, out _), "Cone trial reset failed.");
                Number(120, Shape(document, created.Name).Values[1], "Default height");

                var rotated = Derive(document, edited.Text, created.Name, LuaPrimitiveSignatures.RotateOperation, 0, 0, 0, 0, 1, 0, 90);
                document = fixture.SaveScriptAndReopen(edited.Text, rotated.Text);
                cone = Shape(document, rotated.Name);
                Number(120, cone.Values[1], "Reopened rotated cone height");
                Number(90, cone.Steps.Single().Values[6], "Rotation angle");
                Check(document.ResultBodies.Count() == 2 && rotated.Text.Contains("local unrelated = 17"),
                    "Rotation altered unrelated Lua or created a duplicate body.");
            }
        }
    }
}
