using System;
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
                CheckStandaloneTangentRemoval(fixture);
                CheckConsumedTangentEdit(fixture);
            }
        }
        private static void CheckStandaloneTangentRemoval(Fixture fixture)
        {
            const string declaration = "local a = CreateBlock(100,100,100)\n";
            const string flag = "a:ShowTangentEdges(false)\n";
            const string publication = "local g = ModelGeometry()\ng:AddSolid(a)\nStyle.SetDetailedGeometry(g)\n";
            string source = declaration + flag + publication;
            var document = fixture.SaveScriptAndReopen(fixture.Template.Script, source);
            var action = document.Model.ResultSolids.Single().Id;
            var removal = document.PrepareRemoval(source, action, out var error);
            Check(removal != null && removal.Text == declaration + publication, error ?? "Removing a standalone flag must keep AddSolid(a).");
            document.Accept(removal);
            Check(document.Model.ResultSolids.Single().Name == "a", "Standalone removal lost body publication.");

            const string second = "a:ShowTangentEdges( -- keep flag comment\n    true)\n";
            string repeated = declaration + flag + second + publication;
            document = fixture.SaveScriptAndReopen(source, repeated);
            action = document.Model.ResultSolids.Single().Id;
            removal = document.PrepareRemoval(repeated, action, out error);
            Check(removal != null && removal.Text.Contains("-- keep flag comment") &&
                removal.Text.Contains(flag) && !removal.Text.Contains("true)") &&
                removal.Text.Split(new[] { "g:AddSolid(a)" }, StringSplitOptions.None).Length == 2,
                error ?? "Removing a repeated standalone flag changed the preceding flag or publication/comments.");
            document.Accept(removal);
            Check(!document.ResultBodies.Single().Shape.ShowTangentEdges, "Removing repeated flag did not restore the previous flag.");

            string existingConsumer = declaration + "local b = CreateSphere(60)\nlocal result = Unite(a,b)\n" +
                flag + publication.Replace("g:AddSolid(a)", "g:AddSolid(a)\ng:AddSolid(result)");
            document = fixture.SaveScriptAndReopen(repeated, existingConsumer);
            action = document.Model.Nodes.Single(node => node.Operation == LuaPrimitiveSignatures.TangentEdgesOperation).Id;
            removal = document.PrepareRemoval(existingConsumer, action, out error);
            Check(removal != null && removal.Text == existingConsumer.Replace(flag, string.Empty),
                error ?? "A previous Boolean consumer prevented restoring the same published binding.");
            document.Accept(removal);
            Check(document.Model.ResultSolids.Select(node => node.Name).OrderBy(name => name).SequenceEqual(new[] { "a", "result" }),
                "Removing a standalone flag lost its published predecessor used by an earlier consumer.");

            string consumed = declaration + flag + "local b = CreateSphere(60)\nlocal result = Unite(a,b)\n" +
                publication.Replace("g:AddSolid(a)", "g:AddSolid(result)");
            document = fixture.SaveScriptAndReopen(existingConsumer, consumed);
            action = document.Model.Nodes.Single(node => node.Operation == LuaPrimitiveSignatures.TangentEdgesOperation).Id;
            Check(document.PrepareRemoval(consumed, action, out _) == null, "Removal silently deleted a flag still used by a Boolean.");
            removal = document.PrepareCascadeRemoval(consumed, action, out error);
            Check(removal != null && !removal.Text.Contains("ShowTangentEdges(") && !removal.Text.Contains("Unite(") &&
                removal.Text.Contains("g:AddSolid(a)") && removal.Text.Contains("g:AddSolid(b)"),
                error ?? "Cascade removal of a consumed standalone flag did not release its operands.");

            string alias = declaration + "local shown = a:ShowTangentEdges(false)\nshown:ShowTangentEdges(true)\n" +
                publication.Replace("AddSolid(a)", "AddSolid(shown)");
            document = fixture.SaveScriptAndReopen(consumed, alias);
            action = document.Model.ResultSolids.Single().Id;
            removal = document.PrepareRemoval(alias, action, out error);
            Check(removal != null && removal.Text == alias.Replace("shown:ShowTangentEdges(true)\n", string.Empty),
                error ?? "Standalone removal changed a legacy alias declaration or its AddSolid.");
        }

        private static void CheckConsumedTangentEdit(Fixture fixture)
        {
            foreach (bool alias in new[] { false, true })
            {
                string declaration = alias ? "local shown = a:ShowTangentEdges(false)" : "a:ShowTangentEdges(false)";
                string binding = alias ? "shown" : "a";
                string source = "local a = CreateRightCircularCylinder(30, 50)\n" + declaration +
                    "\nlocal b = CreateSphere(30)\nlocal result = Unite(" + binding + ",b)\n" +
                    "local g = ModelGeometry()\ng:AddSolid(result)\nStyle.SetDetailedGeometry(g)";
                var document = fixture.SaveScriptAndReopen(fixture.Template.Script, source);
                var action = document.Model.Nodes.Single(node => node.Operation == LuaPrimitiveSignatures.TangentEdgesOperation).Id;
                Check(!document.CanDerive(source, action, LuaPrimitiveSignatures.TangentEdgesOperation) &&
                    document.CanToggleTangentEdges(source, action),
                    "A terminal consumed flag must be editable without allowing a new declaration.");
                var edit = document.PrepareEdit(new ConstructionEditRequest(source, LuaPrimitiveSignatures.TangentEdgesOperation,
                    action, new[] { 1d }, new StyleParameterOption[1]), out var error);
                Check(edit != null && edit.Text == source.Replace("ShowTangentEdges(false)", "ShowTangentEdges(true)"),
                    error ?? "In-place edit of consumed flag changed the surrounding Boolean Lua.");
                document.Accept(edit);
                Check(Shape(document, "result").Operands[0].ShowTangentEdges, "Consumed operand did not receive edited flag.");
            }
        }
    }
}
