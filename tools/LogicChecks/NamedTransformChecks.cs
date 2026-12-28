using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void NamedTransformRoundTrip()
        {
            const string operation = LuaPrimitiveSignatures.TransformOperation;
            const string declarations =
                "local frame = Placement3D(Point3D(100,200,30), Vector3D(0,0,1), Vector3D(0,1,0))\n" +
                "local alternate = Placement3D(Point3D(0,0,0), Vector3D(0,0,1), Vector3D(1,0,0))\n";
            const string body = "local body = CreateSphere(2, Point3D(10,20,3)):Shift(20,0,0):Rotate(Axis3D(Point3D(0,0,0), Vector3D(0,0,1)), math.rad(90))";
            const string publication = "\nlocal geometry = ModelGeometry()\ngeometry:AddSolid(body)\nStyle.SetDetailedGeometry(geometry)";
            string source = declarations + body + "\nlocal unrelated = 17 -- untouched" + publication;
            using (var fixture = new Fixture("transforms.lua"))
            {
                fixture.Open();
                var document = fixture.SaveScriptAndReopen(fixture.Template.Script, source);
                var input = document.Model.ResultSolids.Single().Id;
                var frame = Id(document, "frame");
                Check(document.TransformPlacementChoices(source, null, input).Any(choice => choice.Id == frame), "Visible frame missing.");
                Check(!document.CanDerive(source, frame, operation), "Transform offered for auxiliary frame.");
                var request = new ConstructionEditRequest(source, operation, null, Array.Empty<double>(), Array.Empty<StyleParameterOption>(),
                    inputId: input, placementId: frame);
                var created = document.PrepareEdit(request, out var error);
                Check(created != null, error ?? "Named transform was not created.");
                Check(created.Text == source.Replace(body, body + ":Transform(frame:GetMatrix())"), "Source neighbors or order changed.");
                document = fixture.SaveScriptAndReopen(source, created.Text);
                var shape = Shape(document, created.Name);
                Check(shape.Placement == null && shape.Steps.Select(step => step.Operation).SequenceEqual(new[] { "Shift", "Rotate", operation }),
                    "Constructor placement and terminal frame transform conflated.");
                var node = document.Model.GetNode(Id(document, created.Name));
                Check(node.Inputs.Count == 2 && node.Inputs[0].ConsumesSolid && !node.Inputs[1].ConsumesSolid && node.Inputs[1].NodeId == Id(document, "frame"),
                    "Frame link is not a non-consuming dependency.");
                var editable = document.GetEditablePrimitive(created.Text, node.Id);
                Check(editable.Values.Length == 0 && editable.PlacementId == Id(document, "frame"), "Transform card lost frame binding.");
                var updatedFrame = new[] {150d,200,30,0,0,1,0,1,0};
                var moved = document.PrepareEdit(new ConstructionEditRequest(created.Text, LuaPrimitiveSignatures.PlacementOperation,
                    Id(document, "frame"), updatedFrame, new StyleParameterOption[9]), out error);
                Check(moved != null && moved.Text.Contains(":Transform(frame:GetMatrix())"), error ?? "Frame edit broke consumer.");
                document = fixture.SaveScriptAndReopen(created.Text, moved.Text);
                var terminalStep = Shape(document, created.Name).Steps.Last();
                Check(terminalStep.Values.SequenceEqual(updatedFrame) && Shape(document, created.Name).Steps.Count == 3, "Frame edit duplicated transformation.");
                var alternate = document.PrepareEdit(new ConstructionEditRequest(moved.Text, operation, Id(document, created.Name),
                    Array.Empty<double>(), Array.Empty<StyleParameterOption>(), placementId: Id(document, "alternate"), changePlacementBinding: true), out error);
                Check(alternate != null && alternate.Text == moved.Text.Replace("frame:GetMatrix()", "alternate:GetMatrix()"), error ?? "Rebinding changed neighboring Lua.");

                string standalone = declarations + "local original = CreateSphere(2)\nlocal body = original:Shift(20,0,0):Transform(frame:GetMatrix())" + publication;
                document = fixture.SaveScriptAndReopen(moved.Text, standalone);
                Check(document.VisualizationDiagnostic == null && document.ResultBodies.Single().Shape.Steps.Select(s => s.Operation).SequenceEqual(new[] { "Shift", operation }),
                    "Standalone declaration chain lost operation.");
                string late = "local body = CreateSphere(2)\n" + declarations + publication;
                document = fixture.SaveScriptAndReopen(standalone, late);
                Check(!document.TransformPlacementChoices(late, null, Id(document, "body")).Any(), "Later frame offered for an earlier declaration.");
            }
        }
    }
}
