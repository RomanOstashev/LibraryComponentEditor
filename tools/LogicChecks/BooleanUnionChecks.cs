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
                CheckUnsupportedBooleanForms(fixture, document, original);
                var group = new[] { Id(document, "support_b"), Id(document, "housing"), Id(document, "support_a") };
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

        private static void CheckUnsupportedBooleanForms(Fixture fixture, LuaConstructionDocument document, string original)
        {
            const string prefix = @"local a = CreateBlock(100, 100, 100)
local b = CreateBlock(100, 100, 100):Shift(40, 0, 0)
";
            const string publication = @"
local geometry = ModelGeometry()
geometry:AddSolid(u)
Style.SetDetailedGeometry(geometry)
";
            foreach (string declaration in new[] {
                "local operands = {a, b}\nlocal u = Unite(operands)",
                "local u = Unite({[1] = a, [2] = b})",
                "local u = Unite({first = a, second = b})",
                "local u = Unite({a, a})",
                "local u = Unite({a, unknown})",
                "local u = Unite(a, b, a)",
                "local u = Unite{a, b}",
                "local u = Subtract(a, b:Clone())",
                "local u = Intersect(a, unknown)",
                "local Unite = function(x, y) return x end\nlocal u = Unite(a, b)",
                "local u = (_G.Unite)(a, b)",
                "local u = _G['Unite'](a, b)",
                "local u; u = Unite(a, b)",
                // The operands are declared after this unresolved assignment, so
                // their names alone cannot prove that the target is still STDL.
                "_G.Unite = function(x, y) return x end\n" + prefix + "local u = Unite(a, b)",
                "function _G.Unite(x, y) return x end\n" + prefix + "local u = Unite(a, b)"
            })
            {
                string source = prefix + declaration + publication;
                var analysis = fixture.Parser.Analyze(source);
                Check(analysis.Diagnostic == null && analysis.VisualizationDiagnostic != null &&
                    fixture.Parser.Check(source) == null, "Unsupported Boolean form was not a visual-only warning: " + declaration);
                Check(!analysis.Constructions.Any(item => LuaPrimitiveSignatures.IsBoolean(item.Operation)),
                    "An unsupported call was guessed as an editable Boolean: " + declaration);
                document.Refresh(original, fixture.Parser.Analyze(original));
                var oldId = document.Model.ResultSolids.First().Id;
                document.Refresh(source, analysis);
                Check(document.IsVisualizationBlocked(source) && !document.IsCurrent(source) &&
                    !document.ResultBodies.Any() && !document.CanRemove(source, oldId),
                    "Unsupported Boolean source left an editable or visible stale model: " + declaration);
                var empty = document.Model;
                document.Refresh(source, fixture.Parser.Analyze(source));
                Check(ReferenceEquals(empty, document.Model), "An unchanged visual warning recreated the empty model.");
            }

            // The direct syntactic warning must survive without an AddSolid or
            // publication attempt to catch it independently.
            foreach (string declaration in new[] {
                "local u = (_G.Unite)(a, b)",
                "local u = _G['Subtract'](a, b)",
                "local u = _ENV.Intersect(a, b)",
                "local u = Subtract(a, b:Clone())"
            })
                Check(fixture.Parser.Analyze(prefix + declaration).VisualizationDiagnostic != null,
                    "An unsupported direct STDL Boolean was not diagnosed: " + declaration);

            // A same-named utility member is not a global STDL operation.
            // Retain the already-published subtraction and its recognized inputs.
            string cut = prefix + "local c = Subtract(a, b)" + publication.Replace("AddSolid(u)", "AddSolid(c)");
            foreach (string unrelated in new[] {
                "\nlocal arithmetic = {Subtract = function(x, y) return x-y end}\nlocal x = arithmetic.Subtract(2, 1)",
                "\nlocal arithmetic = {Subtract = function(self, x, y) return x-y end}\nlocal x = arithmetic:Subtract(2, 1)",
                "\nlocal _G = {Subtract = function(x, y) return x-y end}\nlocal x = _G.Subtract(2, 1)",
                "\ndo local _G = {Subtract = function(x, y) return x-y end}; local x = _G.Subtract(2, 1) end"
            })
            {
                string source = cut + unrelated;
                var analysis = fixture.Parser.Analyze(source);
                document.Refresh(source, analysis);
                Check(analysis.Diagnostic == null && analysis.VisualizationDiagnostic == null && document.IsCurrent(source) &&
                    document.ResultBodies.Count() == 1 && document.Model.ResultSolids.Single().Name == "c" &&
                    Shape(document, "c").Operation == LuaPrimitiveSignatures.SubtractOperation &&
                    document.Model.GetNode(Id(document, "c")).Inputs.Select(input => document.Model.GetNode(input.NodeId).LuaName)
                        .SequenceEqual(new[] { "a", "b" }),
                    "A user-defined utility member hid the recognized published Boolean: " + unrelated);
            }

            // A nested executable assignment can change the global function
            // before entirely new, otherwise recognizable operand declarations.
            string supported = prefix + "local u = Unite({a, b})" + publication;
            foreach (string shadow in new[] {
                "do _G.Unite = function(x, y) return x end end",
                "do Unite = function(x, y) return x end end",
                "if true then _G['Unite'] = function(x, y) return x end end",
                "for i = 1, 1 do Unite = function(x, y) return x end end",
                "do function Unite(x, y) return x end end",
                "do function _G.Unite(x, y) return x end end"
            })
            {
                string source = shadow + "\n" + supported.Replace("Unite({a, b})", "Unite(a, b)");
                var analysis = fixture.Parser.Analyze(source);
                document.Refresh(source, analysis);
                Check(analysis.Diagnostic == null && analysis.VisualizationDiagnostic?.Contains("Вызов Unite") == true &&
                    !analysis.Constructions.Any(item => item.Operation == LuaPrimitiveSignatures.UniteOperation) &&
                    document.IsVisualizationBlocked(source) && !document.ResultBodies.Any(),
                    "A nested global write was mistaken for a built-in Boolean: " + shadow);
            }
            foreach (string harmless in new[] {
                "do local Unite = function(x, y) return x end; Unite = function(x, y) return y end end",
                "do local Unite; function Unite(x, y) return x end end",
                "do local _G = {}; _G.Unite = function(x, y) return x end end",
                "local function unused() _G.Unite = function(x, y) return x end end",
                "function unused() Unite = function(x, y) return x end end",
                "local unused = function() _G.Unite = function(x, y) return x end end"
            })
            {
                string source = harmless + "\n" + supported;
                var analysis = fixture.Parser.Analyze(source);
                document.Refresh(source, analysis);
                Check(analysis.Diagnostic == null && analysis.VisualizationDiagnostic == null && document.IsCurrent(source) &&
                    document.ResultBodies.Count() == 1 && Shape(document, "u").Operation == LuaPrimitiveSignatures.UniteOperation,
                    "A local or deferred global write hid genuine STDL geometry: " + harmless);
            }

            // Explicit bodies still work, and replacing the source warning re-enables editing.
            document.Refresh(supported, fixture.Parser.Analyze(supported));
            Check(document.IsCurrent(supported) && !document.IsVisualizationBlocked(supported) &&
                document.ResultBodies.Count() == 1, "The explicit table form did not recover the visual model.");
            foreach (string harmless in new[] {
                "local function unused() return Unite(a, b) end\n",
                "local unused = function() return Unite(a, b) end\n",
                "local note = opaqueFunction()\n"
            })
            {
                string independent = harmless + supported;
                var analysis = fixture.Parser.Analyze(independent);
                document.Refresh(independent, analysis);
                Check(analysis.VisualizationDiagnostic == null && document.IsCurrent(independent) &&
                    document.ResultBodies.Count() == 1, "An unrelated fragment hid independently recognized Boolean geometry.");
            }
            document.Refresh(original, fixture.Parser.Analyze(original));
            Check(document.IsCurrent(original), "The original supported model did not recover.");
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
