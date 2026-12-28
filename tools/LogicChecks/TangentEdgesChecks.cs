using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void TangentEdgesRoundTrip()
        {
            using (var fixture = new Fixture("transforms.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                const string operation = LuaPrimitiveSignatures.TangentEdgesOperation;
                Check(Shape(document, "seed").ShowTangentEdges, "Default tangent visibility is on.");
                Check(document.PrepareEdit(new ConstructionEditRequest(original, operation, null,
                    new[] { 2d }, new StyleParameterOption[1], inputId: Id(document, "seed")), out _) == null,
                    "Non-boolean flag was accepted.");
                var hidden = Derive(document, original, "seed", operation, 0);
                Check(hidden.Text.Contains(":ShowTangentEdges(false)") && hidden.Text.Contains("-- keep seed"),
                    "Boolean flag was not serialized as STDL or neighboring comment was lost.");
                document = fixture.SaveScriptAndReopen(original, hidden.Text);
                var flag = document.Model.GetNode(Id(document, hidden.Name));
                Check(flag.TangentEdgesVisible == false && flag.Arguments.Count == 0,
                    "Hidden tangent flag must be a single node without a separate argument.");
                var shape = Shape(document, hidden.Name);
                Check(!shape.ShowTangentEdges && shape.Values.Take(3).SequenceEqual(new[] { 10d, 20, 30 }),
                    "Flag did not round-trip or changed geometry values.");
                var changed = document.PrepareEdit(new ConstructionEditRequest(hidden.Text, operation,
                    Id(document, hidden.Name), new[] { 1d }, new StyleParameterOption[1]), out var error);
                Check(changed != null && changed.Text == hidden.Text.Replace("ShowTangentEdges(false)", "ShowTangentEdges(true)"),
                    error ?? "Toggle should edit the existing terminal flag without duplicating it.");
                document = fixture.SaveScriptAndReopen(hidden.Text, changed.Text);
                Check(Shape(document, changed.Name).ShowTangentEdges, "True flag was not restored.");
                flag = document.Model.GetNode(Id(document, changed.Name));
                Check(flag.TangentEdgesVisible == true && flag.Arguments.Count == 0,
                    "Visible tangent flag must be a single node without a separate argument.");
                const string statement = "local a = CreateRightCircularCylinder(30, 50)\na:ShowTangentEdges(false)\nlocal g = ModelGeometry()\ng:AddSolid(a)\nStyle.SetDetailedGeometry(g)\n";
                document = fixture.SaveScriptAndReopen(changed.Text, statement);
                Check(!document.ResultBodies.Single().Shape.ShowTangentEdges, "Official standalone call before publication was not retained.");
                const string mutation = "local a = CreateRightCircularCylinder(30, 50):ShowTangentEdges(false):Shift(1,2,3)\nlocal b=a:Clone():ShowTangentEdges(true)\nlocal g=ModelGeometry()\ng:AddSolid(a)\ng:AddSolid(b)\nStyle.SetDetailedGeometry(g)";
                document = fixture.SaveScriptAndReopen(statement, mutation);
                var recipe = document.ResultBodies.Select(entry => entry.Shape).ToArray();
                Check(recipe.Length == 2 && recipe.Count(item => item.ShowTangentEdges) == 1 &&
                    recipe.All(item => item.Steps.Any(step => step.Operation == "Shift")),
                    "Independent copy flag or action order was lost.");
                var invalid = fixture.Parser.Analyze(mutation.Replace("ShowTangentEdges(false)", "ShowTangentEdges(1)"));
                Check(invalid.VisualizationDiagnostic != null, "Numeric Lua flag incorrectly accepted as a boolean.");
                const string inherited = "local a = CreateRightCircularCylinder(30, 50):ShowTangentEdges(false)\nlocal b = CreateSphere(30)\nlocal result = Unite(a,b)\nlocal g = ModelGeometry()\ng:AddSolid(result)\nStyle.SetDetailedGeometry(g)";
                document = fixture.SaveScriptAndReopen(mutation, inherited);
                var result = Shape(document, "result");
                Check(result.ShowTangentEdges && !result.ExplicitTangentVisibility.HasValue && result.MayHaveHiddenTangentEdges,
                    "Boolean result without its own flag must retain potential inherited hidden seams, not force default true.");
                string explicitTrue = inherited.Replace("g:AddSolid(result)", "local shown = result:ShowTangentEdges(true)\ng:AddSolid(shown)");
                document = fixture.SaveScriptAndReopen(inherited, explicitTrue);
                result = Shape(document, "shown");
                Check(result.ExplicitTangentVisibility == true && !result.MayHaveHiddenTangentEdges,
                    "Explicit true must override inherited hidden seams.");

            }
        }
    }
}
