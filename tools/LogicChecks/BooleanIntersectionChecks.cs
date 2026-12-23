using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void IntersectionRoundTrip()
        {
            using (var fixture = new Fixture("intersect.lua"))
            {
                var document = fixture.Open();
                var original = fixture.Template.Script;
                var operands = new[] { Id(document, "b"), Id(document, "a") };
                Check(!document.CanBoolean(original, LuaPrimitiveSignatures.IntersectOperation, new[] { operands[0] }) &&
                    !document.CanBoolean(original, LuaPrimitiveSignatures.IntersectOperation, new[] { operands[0], operands[0] }),
                    "Intersection accepted less than two distinct operands.");
                var request = new ConstructionEditRequest(original, LuaPrimitiveSignatures.IntersectOperation, null,
                    Array.Empty<double>(), Array.Empty<StyleParameterOption>(), operands: operands);
                var change = document.PrepareEdit(request, out var diagnostic);
                Check(change != null && change.Text.Contains("Intersect(b, a)") && change.Text.Contains("-- keep source"),
                    diagnostic ?? "Intersection failed to preserve the STDL operands and unrelated source.");
                document = fixture.SaveScriptAndReopen(original, change.Text);
                Check(document.ResultBodies.Count() == 1, "Intersection did not publish exactly one result.");
                var recipe = Shape(document, change.Name);
                Check(recipe.Operands.Count == 2 && recipe.Operation == LuaPrimitiveSignatures.IntersectOperation,
                    "Reopening lost intersection dependency recipes.");
                Number(40, recipe.Operands[0].Values[3], "Default operand placement");
                Check(document.TrySetTrials(Trial(280), out diagnostic), diagnostic ?? "Separated trial rejected.");
                Number(120, Shape(document, change.Name).Operands[0].Values[3], "Separated trial placement");
                Check(document.TrySetTrials(null, out diagnostic), diagnostic ?? "Reset intersection trial failed.");
                Number(40, Shape(document, change.Name).Operands[0].Values[3], "Default placement after reset");
                var removed = document.PrepareCascadeRemoval(change.Text, Id(document, change.Name), out diagnostic);
                Check(removed != null, diagnostic ?? "Deleting intersection failed.");
                document = fixture.SaveScriptAndReopen(change.Text, removed.Text);
                Check(document.Model.ResultSolids.Select(node => node.LuaName).OrderBy(n => n)
                    .SequenceEqual(new[] { "a", "b" }), "Deletion did not restore both operands.");
            }
        }
    }
}
