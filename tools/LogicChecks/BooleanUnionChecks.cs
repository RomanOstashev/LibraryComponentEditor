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
                Check(document.TrySetTrials(null, out diagnostic), diagnostic ?? "Reset union trial failed.");
                Number(200, Shape(document, change.Name).Operands[0].Values[0], "Default support width after reset");

                var removed = document.PrepareCascadeRemoval(change.Text, node.Id, out diagnostic);
                Check(removed != null, diagnostic ?? "Deleting group union failed.");
                document = fixture.SaveScriptAndReopen(change.Text, removed.Text);
                Check(document.Model.ResultSolids.Select(item => item.LuaName).OrderBy(n => n).SequenceEqual(
                    new[] { "housing", "other", "support_a", "support_b" }),
                    "Deleting union did not restore the four original publications.");
            }
        }
    }
}
