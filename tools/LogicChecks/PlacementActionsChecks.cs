using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void PlacementActionsRoundTrip()
        {
            using (var fixture = new Fixture("transforms.lua"))
            {
                fixture.Open();
                string source = "local basis = Placement3D(Point3D(10,0,0), Vector3D(0,0,1), Vector3D(1,0,0))\n"+
                    "local body = CreateRightCircularCylinder(20,120,basis)\nlocal result = ModelGeometry()\nresult:AddSolid(body)\nStyle.SetDetailedGeometry(result)";
                var document = fixture.SaveScriptAndReopen(fixture.Template.Script, source);
                var shift = document.PrepareEdit(new ConstructionEditRequest(source, LuaPrimitiveSignatures.ShiftOperation, null,
                    new[] {20d, 0, 0}, new StyleParameterOption[3], inputId: Id(document, "basis")), out var error);
                Check(shift != null && shift.Text.Contains(":Shift(20, 0, 0)"), error ?? "Basis shift did not generate STDL method.");
                document = fixture.SaveScriptAndReopen(source, shift.Text);
                Number(30, Shape(document, "body").Placement[0], "Body follows shifted basis");
                var shiftId = Id(document, shift.Name);
                Check(document.Model.GetNode(shiftId).Output == ConstructionOutput.Auxiliary, "Basis action became a solid.");
                Check(!document.CanDerive(shift.Text, Id(document, "basis"), LuaPrimitiveSignatures.ShiftOperation), "Intermediate basis selected as terminal.");
                var copy = document.PrepareEdit(new ConstructionEditRequest(shift.Text, LuaPrimitiveSignatures.CloneOperation, null,
                    Array.Empty<double>(), Array.Empty<StyleParameterOption>(), inputId: shiftId), out error);
                Check(copy != null && copy.Text.Contains("= basis:Clone()") && !copy.Text.Contains("AddSolid(placement_"), error ?? "Basis copy not independent auxiliary.");
                document = fixture.SaveScriptAndReopen(shift.Text, copy.Text);
                var rotation = document.PrepareEdit(new ConstructionEditRequest(copy.Text, LuaPrimitiveSignatures.RotateOperation, null,
                    new[] {0d,0,0,0,1,0,90}, new StyleParameterOption[7], inputId: Id(document, copy.Name)), out error);
                Check(rotation != null && rotation.Text.Contains(":Rotate(Axis3D("), error ?? "Basis rotation did not generate STDL method.");
                document = fixture.SaveScriptAndReopen(copy.Text, rotation.Text);
                Number(30, Shape(document, "body").Placement[0], "Independent original origin");
                var rotated = document.GetBasis(Id(document, rotation.Name));
                Check(rotated[0] == 0 && rotated[2] == -30 && rotated[3] == 1 && rotated[5] == 0, "Clone did not rotate correctly.");
                Check(document.Model.ResultSolids.Count == 1, "Basis action polluted geometry publication.");
                Check(document.PlacementChoices(rotation.Text, null).Any(choice => choice.Name == copy.Name && choice.Id == Id(document, rotation.Name)), "Rotated basis not offered by actual Lua variable.");
                string opaque = source.Replace("local body", "local alias = basis\nalias:Shift(20,0,0)\nlocal body");
                Check(fixture.Parser.Analyze(opaque).VisualizationDiagnostic != null, "Unknown mutable basis alias was previewed silently.");
            }
        }
    }
}
