using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void UnionRoundTrip()
        {
            using (var fixture = new Fixture("unite.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                var group = new[] { Id(document, "support_b"), Id(document, "housing"), Id(document, "support_a") };
                foreach (string unsupported in new[] { "Unite(housing, support_a, support_b)", "Unite({housing, housing})",
                    "Unite({first=housing, second=support_a})", "Unite({housing, unknown})" })
                {
                    var analysis = fixture.Parser.Analyze(original.Replace("local geometry = ModelGeometry()",
                        "local invalid_union = " + unsupported + "\nlocal geometry = ModelGeometry()"));
                    Check(!analysis.Constructions.Any(item => item.Operation == LuaPrimitiveSignatures.UniteOperation),
                        "An unsupported table or call was guessed as an editable union: " + unsupported);
                }
                Check(!document.CanBoolean(original, LuaPrimitiveSignatures.UniteOperation, new[] { group[0] }) &&
                    !document.CanBoolean(original, LuaPrimitiveSignatures.UniteOperation, new[] { group[0], group[0] }) &&
                    !document.CanBoolean(original + "\n-- external", LuaPrimitiveSignatures.UniteOperation, group),
                    "Union accepted missing, duplicate or stale operands.");

                var pair = new ConstructionEditRequest(original, LuaPrimitiveSignatures.UniteOperation, null,
                    Array.Empty<double>(), Array.Empty<StyleParameterOption>(), operands: group.Take(2).ToArray());
                var pairChange = document.PrepareEdit(pair, out var diagnostic);
                Check(pairChange != null && pairChange.Text.Contains("Unite(support_b, housing)"),
                    diagnostic ?? "Union of two operands must use the two-argument STDL signature.");

                var request = new ConstructionEditRequest(original, LuaPrimitiveSignatures.UniteOperation, null,
                    Array.Empty<double>(), Array.Empty<StyleParameterOption>(), operands: group);
                var change = document.PrepareEdit(request, out diagnostic);
                Check(change != null, diagnostic ?? "Group union failed.");
                Check(change.Text.Contains("Unite({support_b, housing, support_a})") &&
                    change.Text.Contains("geometry:AddSolid(other) -- unrelated publication") &&
                    change.Text.Contains("-- support a publication") && change.Text.Contains("-- keep source"),
                    "Group union changed operand order or unrelated source.");
                document = fixture.SaveScriptAndReopen(original, change.Text);
                var node = document.Model.GetNode(Id(document, change.Name));
                Check(node.Inputs.Where(input => input.ConsumesSolid).Select(input => document.Model.GetNode(input.NodeId).LuaName)
                    .SequenceEqual(new[] { "support_b", "housing", "support_a" }), "Reopening lost group operands or order.");
                Check(document.ResultBodies.Count() == 2, "Union published an operand twice or removed the unrelated body.");
                var result = Shape(document, change.Name);
                Check(result.Operands.Count == 3, "The union recipe lost a member.");
                Number(200, result.Operands[0].Values[0], "Default support width");
                Check(document.TrySetTrials(Trial(300), out diagnostic), diagnostic ?? "Union trial was rejected.");
                Number(300, Shape(document, change.Name).Operands[0].Values[0], "Trial support width in the union");
                Number(300, document.GetDisplayedBody(Id(document, "support_b")).Values[0], "Displayed operand uses trial width");
                Number(200, document.GetWorkingBody(Id(document, "support_b")).Values[0], "Saved operand ignores trial width");
                Check(document.TrySetTrials(null, out diagnostic), diagnostic ?? "Reset union trial failed.");
                Number(200, Shape(document, change.Name).Operands[0].Values[0], "Default support width after reset");
                Number(200, document.GetDisplayedBody(Id(document, "support_b")).Values[0], "Displayed operand resets to saved width");

                var removed = document.PrepareCascadeRemoval(change.Text, node.Id, out diagnostic);
                Check(removed != null, diagnostic ?? "Deleting group union failed.");
                document = fixture.SaveScriptAndReopen(change.Text, removed.Text);
                Check(document.Model.ResultSolids.Select(item => item.LuaName).OrderBy(n => n).SequenceEqual(
                    new[] { "housing", "other", "support_a", "support_b" }),
                    "Deleting union did not restore the four original publications.");
                CheckMixedBooleanRemoval(fixture, removed.Text);
            }
        }

        private static void CheckMixedBooleanRemoval(Fixture fixture, string prior)
        {
            const string text = @"local block_1 = CreateBlock(100, 100, 100)
local cylinder_1 = CreateRightCircularCylinder(20, 120):Shift(0, 0, -10)
local clone_1 = cylinder_1:Clone():Shift(300, 0, 0)
local subtract_1 = Subtract(block_1, cylinder_1)
local block_2 = CreateBlock(100, 100, 100):Shift(50, 50, 50)
local unite_1 = Unite(block_2, subtract_1)
local geometry = ModelGeometry()
geometry:AddSolid(clone_1)
geometry:AddSolid(unite_1)
Style.SetDetailedGeometry(geometry)
";
            var document = fixture.SaveScriptAndReopen(prior, text);
            var union = Id(document, "unite_1");
            document.Refresh(text, fixture.Parser.Analyze(text));
            Check(Id(document, "unite_1") == union, "Same-source reparse changed the Boolean identity.");
            var removed = document.PrepareRemoval(text, union, out var diagnostic);
            Check(removed != null, diagnostic ?? "Mixed union cancellation failed.");
            document.Accept(removed);
            Check(document.FindConstruction("unite_1") == null &&
                document.Model.ResultSolids.Select(node => node.LuaName).OrderBy(n => n).SequenceEqual(
                    new[] { "block_2", "clone_1", "subtract_1" }), "Mixed union did not release its operands or preserve the copy.");
            var cut = document.PrepareRemoval(removed.Text, Id(document, "subtract_1"), out diagnostic);
            Check(cut != null, diagnostic ?? "Nested subtraction cancellation failed.");
            document.Accept(cut);
            Check(document.FindConstruction("subtract_1") == null &&
                document.Model.ResultSolids.Select(node => node.LuaName).OrderBy(n => n).SequenceEqual(
                    new[] { "block_1", "block_2", "clone_1", "cylinder_1" }), "Sequential cancellation lost released bodies.");
        }
    }
}
