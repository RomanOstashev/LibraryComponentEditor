using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private const string InlineBooleanOperands = @"local frame = Placement3D(Point3D(10,20,0), Vector3D(0,0,1), Vector3D(1,0,0))
local a = CreateBlock(100,100,100)
local b = CreateSphere(60)
local c = CreateBlock(20,20,120)
";
        private const string InlineBooleanPublication = @"local geometry = ModelGeometry()
geometry:AddSolid(result)
Style.SetDetailedGeometry(geometry)
";
        private const string HiddenTangentCall = ":ShowTangentEdges(false)";
        private const string InlineBooleanFlag = "result:ShowTangentEdges:1";

        private static void BooleanInlineChains()
        {
            using (var fixture = new Fixture("transforms.lua"))
            {
                var document = fixture.Open();
                foreach (string call in new[] { "Unite(a, b)", "Unite({a, b, c})", "Subtract(a, b)", "Intersect(b, a)" })
                {
                    string declaration = "local result = " + call;
                    string text = InlineBooleanOperands + declaration + " -- keep tail\n" + InlineBooleanPublication;
                    document = fixture.SaveScriptAndReopen(fixture.Template.Script, text);
                    var root = Id(document, "result");
                    var inputNames = document.Model.GetNode(root).Inputs.Select(input => document.Model.GetNode(input.NodeId).Name).ToArray();
                    var hidden = Derive(document, text, "result", LuaPrimitiveSignatures.TangentEdgesOperation, 0d);
                    Check(hidden.Name == InlineBooleanFlag && hidden.Text == text.Replace(declaration, declaration + HiddenTangentCall),
                        "The generator did not extend the Boolean declaration exactly: " + call);
                    Check(Id(document, "result") == root && document.Model.GetRole(root) == ConstructionRole.Operand &&
                        document.Model.GetNode(root).Inputs.Select(input => document.Model.GetNode(input.NodeId).Name).SequenceEqual(inputNames),
                        "Inline generation changed root identity, inputs or their order.");
                    var flag = document.Model.GetNode(Id(document, hidden.Name));
                    Check(flag.Inputs.Single().NodeId == root && flag.Inputs.Single().ConsumesSolid &&
                        flag.LuaName == "result" && document.Model.SceneRoot(flag.Id) == root &&
                        flag.TangentEdgesVisible == false && flag.Arguments.Count == 0,
                        "An inline flag must remain an action of the same physical Boolean body.");
                    Check(Shape(document, hidden.Name).Operands.Count == inputNames.Length &&
                        !Shape(document, hidden.Name).ShowTangentEdges &&
                        document.ResultBodies.Count() == 1, "The flag published something other than the original Boolean.");
                    document = fixture.SaveScriptAndReopen(text, hidden.Text);
                    root = Id(document, "result");
                    var removed = document.PrepareRemoval(hidden.Text, Id(document, hidden.Name), out var error);
                    Check(removed != null && removed.Text == text, error ?? "Removing the terminal flag did not restore the declaration.");
                    document.Accept(removed);
                    Check(document.ResultBodies.Single().Id == Id(document, "result"), "Removing an inline flag failed to republish the Boolean.");

                    var shifted = Derive(document, removed.Text, "result", LuaPrimitiveSignatures.ShiftOperation, 1, 2, 3);
                    Check(shifted.Text == text.Replace(declaration, declaration + ":Shift(1, 2, 3)"),
                        "Shift of a Boolean body was not appended inline.");
                    var rotated = Derive(document, shifted.Text, shifted.Name, LuaPrimitiveSignatures.RotateOperation, 0, 0, 0, 0, 0, 1, 90);
                    var scaled = Derive(document, rotated.Text, rotated.Name, LuaPrimitiveSignatures.ScaleOperation, 0, 0, 0, 2, 1, 1);
                    var frame = Id(document, "frame");
                    var transformed = document.PrepareEdit(new ConstructionEditRequest(scaled.Text, LuaPrimitiveSignatures.TransformOperation,
                        null, Array.Empty<double>(), Array.Empty<StyleParameterOption>(), inputId: Id(document, scaled.Name), placementId: frame), out error);
                    Check(transformed != null && transformed.Text.Contains(":Shift(1, 2, 3):Rotate(") && transformed.Text.Contains(":Scale(") &&
                        transformed.Text.Contains(":Transform(frame:GetMatrix()) -- keep tail") &&
                        transformed.Text.Contains("geometry:AddSolid(result)"), error ?? "A named transformation broke the Boolean method chain.");
                    document.Accept(transformed);
                    Check(Shape(document, transformed.Name).Steps.Select(step => step.Operation)
                        .SequenceEqual(new[] { "Shift", "Rotate", "Scale", "Transform" }), "Inline method order was not retained.");
                    var final = document.Model.GetNode(Id(document, transformed.Name));
                    Check(final.Inputs.Count == 2 && final.Inputs[1].NodeId == frame && !final.Inputs[1].ConsumesSolid &&
                        document.Model.SceneRoot(final.Id) == root, "Named frame or Boolean physical identity was lost.");
                    var restored = document.PrepareCascadeRemoval(transformed.Text, root, out error);
                    Check(restored != null && !restored.Text.Contains("local result =") &&
                        inputNames.All(name => restored.Text.Contains("geometry:AddSolid(" + name + ")")) &&
                        restored.Text.Contains("-- keep tail"), error ?? "Boolean cancellation failed after a method chain.");
                }
                CheckInlineSubtractionEdit(fixture);
                CheckInlineSharedBoolean(fixture);
                foreach (string newline in new[] { "\n", "\r\n" })
                    CheckLateBooleanPlacement(fixture, newline);
                CheckInlineBooleanGuards(fixture);
            }
        }

        private static void CheckInlineSubtractionEdit(Fixture fixture)
        {
            string text = InlineBooleanOperands + @"local result = -- keep declaration
    Subtract(a, -- retain operand comment
        b):ShowTangentEdges(false) -- keep publication chain
local geometry = ModelGeometry()
geometry:AddSolid(result)
geometry:AddSolid(c)
Style.SetDetailedGeometry(geometry)
";
            var document = fixture.SaveScriptAndReopen(fixture.Template.Script, text);
            var root = Id(document, "result");
            var terminal = Id(document, InlineBooleanFlag);
            var b = Id(document, "b");
            var c = Id(document, "c");
            Check(document.SubtractionChoices(text, root).Contains(c) &&
                document.CanEditSubtraction(text, root, new[] { Id(document, "a"), c }),
                "An inline subtraction lost its lexical operand choices.");
            var edit = document.PrepareEdit(new ConstructionEditRequest(text, LuaPrimitiveSignatures.SubtractOperation, root,
                Array.Empty<double>(), Array.Empty<StyleParameterOption>(), operands: new[] { Id(document, "a"), c }), out var error);
            Check(edit != null, error ?? "Could not edit subtraction with a trailing method.");
            document.Accept(edit);
            Check(Id(document, "result") == root && Id(document, InlineBooleanFlag) == terminal &&
                edit.Text.Contains("c):ShowTangentEdges(false)") && edit.Text.Contains("-- retain operand comment") &&
                !edit.Text.Contains("geometry:AddSolid(c)") && edit.Text.Contains("geometry:AddSolid(b)") &&
                document.Model.ResultSolids.Select(node => node.Id).OrderBy(id => id).SequenceEqual(new[] { b, terminal }.OrderBy(id => id)),
                "Editing operands rewrote the chain, changed the terminal identity or lost publication.");
            var cancel = document.PrepareCascadeRemoval(edit.Text, root, out error);
            Check(cancel != null && !cancel.Text.Contains("ShowTangentEdges(") && !cancel.Text.Contains("Subtract(") &&
                cancel.Text.Contains("-- keep declaration") && cancel.Text.Contains("-- retain operand comment") &&
                cancel.Text.Contains("-- keep publication chain") &&
                new[] { "a", "b", "c" }.All(name => cancel.Text.Contains("geometry:AddSolid(" + name + ")")),
                error ?? "Cascade cancellation lost source comments or released operands.");
        }

        private static void CheckInlineSharedBoolean(Fixture fixture)
        {
            const string rootDeclaration = "local result = Unite(a, b)";
            string consumed = InlineBooleanOperands + rootDeclaration + "\n" +
                "local next = Subtract(result, c)\n" + InlineBooleanPublication.Replace("AddSolid(result)", "AddSolid(next)");
            var document = fixture.SaveScriptAndReopen(fixture.Template.Script, consumed);
            var hidden = Derive(document, consumed, "result", LuaPrimitiveSignatures.TangentEdgesOperation, 0);
            Check(hidden.Text == consumed.Replace(rootDeclaration, rootDeclaration + HiddenTangentCall) &&
                !Shape(document, "next").Operands[0].ShowTangentEdges, "A consumed Boolean cannot be edited inline before its consumer.");
            string separatelyPublished = consumed.Replace("geometry:AddSolid(next)", "geometry:AddSolid(next)\ngeometry:AddSolid(result)");
            document = fixture.SaveScriptAndReopen(consumed, separatelyPublished);
            var separate = Derive(document, separatelyPublished, "result", LuaPrimitiveSignatures.ShiftOperation, 30, 0, 0);
            Check(separate.Text.Contains(rootDeclaration + "\n") && separate.Text.Contains("local next = Subtract(result, c)") &&
                separate.Text.Contains("local " + separate.Name + " = result:Shift(30, 0, 0)") &&
                separate.Text.Contains("geometry:AddSolid(" + separate.Name + ")") &&
                Shape(document, "next").Operands[0].Steps.Count == 0 && Shape(document, separate.Name).Steps.Count == 1,
                "Generation moved an earlier Boolean consumer instead of creating a safe separate binding.");
        }

        private static void CheckLateBooleanPlacement(Fixture fixture, string newline)
        {
            const string method = LuaPrimitiveSignatures.TransformOperation;
            const string lateFrame = "local late = Placement3D(Point3D(30,40,0), Vector3D(0,0,1), Vector3D(1,0,0))\n";
            // Verbatim constants follow the checkout's line endings. Normalize
            // this fixture explicitly so both LF and CRLF run on every OS.
            string SourceWithNewline(string source) => source.Replace("\r\n", "\n").Replace("\n", newline);
            string text = SourceWithNewline(InlineBooleanOperands + "local result = Unite(a, b) -- keep declaration\n" +
                lateFrame + InlineBooleanPublication);
            // Keep the earlier frame available inline; choose a different frame
            // that only exists at the safe publication insertion point.
            var document = fixture.SaveScriptAndReopen(fixture.Template.Script, text);
            var result = Id(document, "result");
            var late = Id(document, "late");
            Check(document.CanDerive(text, result, method) &&
                document.TransformPlacementChoices(text, null, result).Any(choice => choice.Id == late),
                "A later frame was not offered for a published Boolean result.");
            var changed = document.PrepareEdit(new ConstructionEditRequest(text, method, null, Array.Empty<double>(),
                Array.Empty<StyleParameterOption>(), inputId: result, placementId: late), out var error);
            Check(changed != null, error ?? "The later frame was rejected.");
            Check(changed.Name == "transform_1" && changed.Text == text.Replace("geometry:AddSolid(result)",
                "local transform_1 = result:Transform(late:GetMatrix())" + newline + "geometry:AddSolid(transform_1)"),
                "Later frame must use a separate call without moving the Boolean declaration or changing line endings.");
            document.Accept(changed);
            Check(Shape(document, "transform_1").Steps.Single().Values.Take(3).SequenceEqual(new[] { 30d, 40, 0 }),
                "Separate named transform did not bind the later frame.");
            string consumed = SourceWithNewline(InlineBooleanOperands + "local result = Unite(a, b)\n" + lateFrame +
                "local next = Subtract(result, c)\n" + InlineBooleanPublication.Replace("AddSolid(result)", "AddSolid(next)"));
            document = fixture.SaveScriptAndReopen(text, consumed);
            result = Id(document, "result");
            Check(!document.TransformPlacementChoices(consumed, null, result).Any(choice => choice.Id == Id(document, "late")),
                "A late frame offered a transform after an existing Boolean consumer.");
            string earlierConsumer = consumed.Replace("geometry:AddSolid(next)", "geometry:AddSolid(next)" + newline + "geometry:AddSolid(result)");
            document = fixture.SaveScriptAndReopen(consumed, earlierConsumer);
            result = Id(document, "result");
            changed = document.PrepareEdit(new ConstructionEditRequest(earlierConsumer, method, null, Array.Empty<double>(),
                Array.Empty<StyleParameterOption>(), inputId: result, placementId: Id(document, "late")), out error);
            Check(changed != null, error ?? "A safe separate call after an earlier consumer was rejected.");
            document.Accept(changed);
            Check(Shape(document, "next").Operands[0].Steps.Count == 0 &&
                Shape(document, changed.Name).Steps.Single().Operation == method,
                "Late frame changed an earlier Boolean consumer.");
        }

        private static void CheckInlineBooleanGuards(Fixture fixture)
        {
            foreach (string declaration in new[]
            {
                "local result = Unite(a, a):ShowTangentEdges(false)",
                "local result = Unite({first = a, second = b}):ShowTangentEdges(false)",
                "local result = Unite(a, b):ShowTangentEdges(1)",
                "local result = Intersect(a, missing):Shift(1,2,3)",
                "local Unite = function(x, y) return x end\nlocal result = Unite(a, b):ShowTangentEdges(false)",
                "do _G.Unite = function(x,y) return x end end\n" + InlineBooleanOperands + "local result = Unite(a, b):Shift(1,2,3)"
            })
            {
                var analysis = fixture.Parser.Analyze(InlineBooleanOperands + declaration + "\n" + InlineBooleanPublication);
                Check(analysis.Diagnostic == null && analysis.VisualizationDiagnostic != null &&
                    !analysis.Constructions.Any(entry => LuaPrimitiveSignatures.IsBoolean(entry.Operation)),
                    "Unsafe Boolean chain became editable: " + declaration);
            }
        }
    }
}
