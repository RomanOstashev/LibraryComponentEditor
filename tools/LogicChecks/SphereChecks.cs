using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void SphereRoundTrip()
        {
            using (var fixture = new Fixture("transforms.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                const string operation = LuaPrimitiveSignatures.SphereOperation;
                var bindings = new StyleParameterOption[4];
                var invalid = document.PrepareEdit(new ConstructionEditRequest(original, operation, null,
                    new[] { 0d, 0, 0, 80 }, bindings), out _);
                Check(invalid == null && document.IsCurrent(original), "Zero radius altered the model.");

                var created = document.PrepareEdit(new ConstructionEditRequest(original, operation, null,
                    new[] { 50d, 0, 0, 0 }, bindings), out var error);
                Check(created != null, error ?? "Sphere creation failed.");
                Check(created.Name == "sphere_1" && created.Text.Contains("CreateSphere(50)") &&
                    created.Text.Contains("geometry:AddSolid(sphere_1)") && created.Text.Contains("local unrelated = 17"),
                    "Default sphere did not preserve existing publication or use the implicit center.");
                document.Accept(created);
                Guid id = Id(document, created.Name);
                var edited = document.PrepareEdit(new ConstructionEditRequest(created.Text, operation, id,
                    new[] { 50d, 0, 0, 80 }, bindings, new[] { "Width/4", null, null, null }), out error);
                Check(edited != null, error ?? "Sphere center/formula edit failed.");
                Check(edited.Text.Contains("Point3D(0, 0, 80)") && !edited.Text.Contains("CreateSphere(50, Placement3D"),
                    "Sphere must use Point3D for its center.");
                document = fixture.SaveScriptAndReopen(original, edited.Text);
                var sphere = Shape(document, "sphere_1");
                Check(sphere.Operation == operation && sphere.Values.SequenceEqual(new[] { 50d, 0, 0, 80 }),
                    "Saved sphere radius and center were not restored.");
                Check(document.TrySetTrials(Trial(300), out error), error ?? "Sphere trial failed.");
                Number(75, Shape(document, "sphere_1").Values[0], "Trial radius");
                Number(80, Shape(document, "sphere_1").Values[3], "Unchanged center");
                Check(document.TrySetTrials(null, out _), "Sphere trial reset failed.");
                Number(50, Shape(document, "sphere_1").Values[0], "Default radius after trial");

                var clone = Derive(document, edited.Text, "sphere_1", LuaPrimitiveSignatures.CloneOperation);
                var shift = Derive(document, clone.Text, clone.Name, LuaPrimitiveSignatures.ShiftOperation, 20, 0, 0);
                Check(Shape(document, shift.Name).Operation == operation && document.ResultBodies.Count() == 3,
                    "Sphere copy or displacement did not preserve its geometry and independent publication.");
            }
        }
    }
}
