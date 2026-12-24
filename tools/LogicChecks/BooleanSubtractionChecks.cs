using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void SubtractionRoundTrip()
        {
            using (var fixture = new Fixture("transforms.lua"))
            {
                const string source = @"local a = CreateBlock(100, 100, 100)
local b = CreateBlock(60, 100, 100, Placement3D(Point3D(45, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local c = CreateBlock(20, 20, 200):Shift(0, 0, -50)
local note = 7
local function keep() return note end
local geometry = ModelGeometry()
geometry:AddSolid(a) -- keep publication comment
geometry:AddSolid(b)
geometry:AddSolid(c)
Style.SetDetailedGeometry(geometry)
";
                var document = fixture.Open();
                document = fixture.SaveScriptAndReopen(fixture.Template.Script, source);
                var a = Id(document, "a");
                var b = Id(document, "b");
                var c = Id(document, "c:Shift:1");
                var operation = LuaPrimitiveSignatures.SubtractOperation;
                Check(!document.CanBoolean(source, operation, new[] { a, a }), "Same body accepted twice.");
                Check(!document.CanBoolean(source + "-- stale", operation, new[] { a, b }), "Stale edit accepted.");
                var forward = Subtract(document, source, a, b);
                var reverse = Subtract(document, source, b, a);
                Check(forward.Text.Contains("Subtract(a, b)") && reverse.Text.Contains("Subtract(b, a)"), "Operand order lost.");
                Check(forward.Text.Contains("-- keep publication comment") && forward.Text.Contains("local function keep() return note end") &&
                    !forward.Text.Contains("AddSolid(a)") && !forward.Text.Contains("AddSolid(b)") && forward.Text.Contains("AddSolid(c)"),
                    "Unrelated Lua or publication lost.");
                document = fixture.SaveScriptAndReopen(source, forward.Text);
                var shape = Shape(document, forward.Name);
                Check(shape.Operation == operation && shape.Operands.Count == 2, "Subtraction DAG missing.");
                Number(100, shape.Operands[0].Values[0], "Source width");
                Number(60, shape.Operands[1].Values[0], "Cutter width");
                Number(45, shape.Operands[1].Values[3], "Cutter X");
                var remaining = document.Model.ResultSolids.Select(node => node.Name).OrderBy(n => n).ToArray();
                Check(remaining.SequenceEqual(new[] { "c:Shift:1", forward.Name }.OrderBy(n => n)), "Consumed inputs are published twice.");

                // A shared cutter remains an operand until all consumers release it.
                var second = Subtract(document, forward.Text, Id(document, "c:Shift:1"), Id(document, "b"));
                document.Accept(second);
                var removal = document.PrepareRemoval(second.Text, Id(document, forward.Name), out var error);
                Check(removal != null && removal.Text.Contains("AddSolid(a)") && !removal.Text.Contains("AddSolid(b)"), error ?? "Shared cutter restored too early.");
                document.Accept(removal);
                var release = document.PrepareRemoval(removal.Text, Id(document, second.Name), out error);
                Check(release != null && release.Text.Contains("AddSolid(b)") && release.Text.Contains("AddSolid(c)"), error ?? "Last consumer did not release operands.");

                document = fixture.SaveScriptAndReopen(forward.Text, forward.Text);
                var transform = Derive(document, forward.Text, forward.Name, LuaPrimitiveSignatures.ShiftOperation, 100, 0, 0);
                var shifted = Shape(document, transform.Name);
                Check(shifted.Operation == operation && shifted.Operands.Count == 2 && shifted.Steps.Last().Operation == "Shift",
                    "Transform of a Boolean body lost its operands.");
                CheckSubtractionEdit(fixture, forward.Text);
                CheckDistinctPhysicalOperands(fixture);
                CheckHistoricalSubtraction(fixture);
                CheckConsumedCopyActions(fixture);

            }
        }

        private static void CheckSubtractionEdit(Fixture fixture, string prior)
        {
            const string text = @"local a = CreateBlock(100, 100, 100)
local b = CreateBlock(20, 20, 100)
local c = CreateBlock(10, 10, 100)
local cut = Subtract(a, -- retain this comment
    b)
local later = CreateBlock(5, 5, 5)
local geometry = ModelGeometry()
local final = Unite(cut, later)
geometry:AddSolid(final)
geometry:AddSolid(c)
Style.SetDetailedGeometry(geometry)
";
            var document = fixture.SaveScriptAndReopen(prior, text);
            var target = Id(document, "cut");
            var a = Id(document, "a");
            var b = Id(document, "b");
            var c = Id(document, "c");
            var later = Id(document, "later");
            var final = Id(document, "final");
            Check(document.SubtractionChoices(text, target).OrderBy(id => id).SequenceEqual(new[] { a, b, c }.OrderBy(id => id)),
                "Subtraction choices offered a future declaration or a dependent.");
            Check(!document.CanEditSubtraction(text, target, new[] { a, a })
                && !document.CanEditSubtraction(text, target, new[] { a, later })
                && !document.CanEditSubtraction(text, target, new[] { a, final })
                && !document.CanEditSubtraction(text + " -- stale", target, new[] { a, c }),
                "Unsafe subtraction operand accepted.");
            var change = document.PrepareEdit(new ConstructionEditRequest(text, LuaPrimitiveSignatures.SubtractOperation,
                target, Array.Empty<double>(), Array.Empty<StyleParameterOption>(), operands: new[] { a, c }), out string error);
            Check(change != null, error ?? "Saved subtraction could not be edited.");
            document.Accept(change);
            Check(Id(document, "cut") == target && Id(document, "final") == final &&
                change.Text.Replace("\r\n", "\n").Contains("local cut = Subtract(a, -- retain this comment\n    c)") &&
                change.Text.Contains("local final = Unite(cut, later)") &&
                !change.Text.Contains("AddSolid(c)") && change.Text.Contains("AddSolid(b)") &&
                document.Model.ResultSolids.Select(node => node.Name).OrderBy(n => n).SequenceEqual(new[] { "b", "final" }),
                "Changing a nested subtraction lost identity, comments, dependencies or released geometry.");
            Number(10, document.GetWorkingBody(target).Operands[1].Values[0], "Edited cutter width");
        }

        private static void CheckDistinctPhysicalOperands(Fixture fixture)
        {
            const string ambiguous = @"local a = CreateBlock(100, 100, 100)
local c = CreateBlock(20, 20, 120)
local moved = c:Clone():Shift(30, 0, -10)
local moved_again = moved:Shift(0, 20, 0)
local independent = moved:Clone():Shift(200, 0, 0)
local cut = Subtract(a, moved)
local cut_other = Subtract(a, moved_again)
local geometry = ModelGeometry()
geometry:AddSolid(cut)
geometry:AddSolid(cut_other)
geometry:AddSolid(independent)
Style.SetDetailedGeometry(geometry)
";
            var document = fixture.Open();
            var oldId = document.Model.ResultSolids.First().Id;
            var warning = fixture.Parser.Analyze(ambiguous);
            Check(warning.Diagnostic == null && warning.VisualizationDiagnostic != null && fixture.Parser.Check(ambiguous) == null,
                "Syntactically valid alias source must have a visual-only diagnostic.");
            document.Refresh(ambiguous, warning);
            Check(!document.IsCurrent(ambiguous) && !document.ResultBodies.Any() && !document.CanRemove(ambiguous, oldId),
                "Unsupported aliases left a stale editable model.");
            const string prefix = @"local c = CreateBlock(20, 20, 120)
local moved = c:Clone():Shift(30, 0, -10)
local moved_again = moved:Shift(0, 20, 0)
";
            foreach (string unsupported in new[] {
                prefix + "local duplicate = Intersect(moved, moved_again)",
                prefix + "local duplicate = Intersect(moved_again, moved_again)",
                prefix.Replace("local moved_again =", "local first = Subtract(c, moved)\nlocal moved_again =") +
                    "local second = Subtract(c, moved_again)",
                prefix + "local geometry = ModelGeometry()\ngeometry:AddSolid(moved)"
            })
            {
                var analysis = fixture.Parser.Analyze(unsupported);
                Check(analysis.Diagnostic == null && analysis.VisualizationDiagnostic != null,
                    "Unsupported physical-body alias was presented as a recognized model.");
            }
            string text = ambiguous.Replace("independent = moved:Clone()", "independent = moved_again:Clone()")
                .Replace("cut = Subtract(a, moved)", "cut = Subtract(a, moved_again)");
            document = fixture.SaveScriptAndReopen(fixture.Template.Script, text);
            var first = Id(document, "moved:Shift:1");
            var current = Id(document, "moved_again");
            var clone = Id(document, "independent:Shift:1");
            var a = Id(document, "a");
            var cut = Id(document, "cut");
            var stalePair = new[] { first, current };
            var separateBodies = new[] { current, clone };
            foreach (var operation in new[] { LuaPrimitiveSignatures.SubtractOperation, LuaPrimitiveSignatures.UniteOperation,
                LuaPrimitiveSignatures.IntersectOperation })
            {
                Check(!document.CanBoolean(text, operation, stalePair) &&
                    !document.CanBoolean(text, operation, new[] { first, clone }) &&
                    document.PrepareEdit(new ConstructionEditRequest(text, operation, null,
                        Array.Empty<double>(), Array.Empty<StyleParameterOption>(), operands: stalePair), out _) == null,
                    "Boolean operation accepted a stale or duplicate physical body: " + operation);
                Check(document.CanBoolean(text, operation, separateBodies), "Independent clone was blocked: " + operation);
            }
            var choices = document.SubtractionChoices(text, cut);
            Check(!choices.Contains(first) && choices.Contains(current) && choices.Contains(clone),
                "Stale aliases were offered or legitimate role choices disappeared.");
            Check(!document.CanEditSubtraction(text, cut, stalePair) &&
                document.CanEditSubtraction(text, cut, new[] { current, a }) &&
                document.CanEditSubtraction(text, cut, separateBodies), "Saved roles did not distinguish aliases and independent clones.");
            var changed = document.PrepareEdit(new ConstructionEditRequest(text, LuaPrimitiveSignatures.SubtractOperation, cut,
                Array.Empty<double>(), Array.Empty<StyleParameterOption>(), operands: separateBodies), out var error);
            Check(changed != null && changed.Text.Contains("Subtract(moved_again, independent)") &&
                changed.Text.Contains("Subtract(a, moved_again)"), error ?? "Valid clone replacement changed a separate operation.");

            // Cancellation releases one unchanged shared cutter only after the
            // last consumer, in either order. The old alias is never republished.
            foreach (string firstCut in new[] { "cut", "cut_other" })
            {
                var working = fixture.Open();
                var removed = working.PrepareRemoval(text, Id(working, firstCut), out error);
                Check(removed != null && !removed.Text.Contains("AddSolid(moved_again)") && !removed.Text.Contains("AddSolid(moved)"),
                    error ?? "Cancelling one operation republished the shared cutter.");
                working.Accept(removed);
                var other = firstCut == "cut" ? "cut_other" : "cut";
                var released = working.PrepareRemoval(removed.Text, Id(working, other), out error);
                Check(released != null && released.Text.Contains("AddSolid(moved_again)") && !released.Text.Contains("AddSolid(moved)"),
                    error ?? "The last cancellation failed to restore the current binding.");
            }

            // The previously used body can be transformed for separate publication.
            // The earlier Boolean remains evaluated at the prior version, which
            // cannot be reused as a second Boolean version of that mutable object.
            string separate = text.Replace("geometry:AddSolid(independent)",
                "geometry:AddSolid(independent)\ngeometry:AddSolid(moved_again)");
            document = fixture.SaveScriptAndReopen(text, separate);
            var shifted = Derive(document, separate, "moved_again", LuaPrimitiveSignatures.ShiftOperation, 100, 0, 0);
            Number(0, Shape(document, "cut").Operands[1].Steps.Last().Values[0], "Earlier Boolean retains its original transform");
            Number(100, Shape(document, shifted.Name).Steps.Last().Values[0], "Separate body is shifted");
            Check(!document.CanBoolean(shifted.Text, LuaPrimitiveSignatures.UniteOperation,
                new[] { Id(document, shifted.Name), Id(document, "independent:Shift:1") }),
                "A later mutable version was offered to a second Boolean.");
        }

        private static void CheckHistoricalSubtraction(Fixture fixture)
        {
            const string text = @"local a = CreateBlock(100, 100, 100)
local b = CreateBlock(60, 100, 100, Placement3D(Point3D(45, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local c = CreateBlock(10, 10, 100)
local cut = Subtract(a, b)
local moved = b:Shift(100, 0, 0)
local geometry = ModelGeometry()
geometry:AddSolid(cut)
geometry:AddSolid(moved)
geometry:AddSolid(c)
Style.SetDetailedGeometry(geometry)
";
            var document = fixture.SaveScriptAndReopen(fixture.Template.Script, text);
            var target = Id(document, "cut");
            var a = Id(document, "a");
            var b = Id(document, "b");
            var c = Id(document, "c");
            var moved = Id(document, "moved");
            string operation = LuaPrimitiveSignatures.SubtractOperation;
            Check(document.SubtractionChoices(text, target).SequenceEqual(new[] { a, b, c }) &&
                !document.CanEditSubtraction(text, target, new[] { a, moved }) &&
                !document.CanBoolean(text, operation, new[] { b, c }) &&
                !document.CanDerive(text, b, "Shift") && !document.CanDerive(text, b, "Clone"),
                "The saved historical operand disappeared or leaked into new operations.");
            Check(document.CanEditSubtraction(text, target, new[] { b, a }), "Safe historical operand swap was rejected.");
            var swapped = document.PrepareEdit(new ConstructionEditRequest(text, operation, target,
                Array.Empty<double>(), Array.Empty<StyleParameterOption>(), operands: new[] { b, a }), out string error);
            Check(swapped != null && swapped.Text == text.Replace("Subtract(a, b)", "Subtract(b, a)"),
                error ?? "Historical operand swap changed unrelated source.");
            document.Accept(swapped);
            Number(45, Shape(document, "cut").Operands[0].Values[3], "Swapped subtraction uses the historical cutter placement");
            Number(100, Shape(document, "moved").Steps.Last().Values[0], "Separately published body retains its later shift");
            var replaced = document.PrepareEdit(new ConstructionEditRequest(swapped.Text, operation, target,
                Array.Empty<double>(), Array.Empty<StyleParameterOption>(), operands: new[] { c, a }), out error);
            Check(replaced != null && replaced.Text.Contains("Subtract(c, a)") &&
                replaced.Text.Contains("geometry:AddSolid(moved)") &&
                !replaced.Text.Contains("geometry:AddSolid(b)") && !replaced.Text.Contains("geometry:AddSolid(c)"),
                error ?? "Replacing the historical operand duplicated its later publication.");
        }

        private static void CheckConsumedCopyActions(Fixture fixture)
        {
            const string text = @"local a = CreateBlock(100, 100, 100)
local b = CreateBlock(100, 100, 100):Shift(100, 0, 0)
local c = CreateBlock(20, 20, 120)
local cutter = c:Clone():Shift(30, 0, -10)
local dependent = cutter:Clone():Shift(200, 0, 0)
local first = Subtract(a, cutter)
local second = Subtract(b, cutter)
local geometry = ModelGeometry()
geometry:AddSolid(first)
geometry:AddSolid(second)
geometry:AddSolid(dependent)
Style.SetDetailedGeometry(geometry)
";
            var document = fixture.SaveScriptAndReopen(fixture.Template.Script, text);
            var cutter = Id(document, "cutter:Shift:1");
            Check(document.CanDerive(text, cutter, "Shift") && document.CanDerive(text, cutter, "Rotate") &&
                document.CanDerive(text, cutter, "Clone"), "A consumed current copy did not allow actions.");
            var shift = Derive(document, text, "cutter:Shift:1", "Shift", 20, 0, 0);
            Check(shift.Text.Contains("c:Clone():Shift(30, 0, -10):Shift(20, 0, 0)") &&
                shift.Text.Contains("Subtract(a, cutter)") && shift.Text.Contains("Subtract(b, cutter)") &&
                !shift.Text.Contains("AddSolid(cutter)") && document.ResultBodies.Count() == 3,
                "Moving an operand lost or republished an existing result.");
            foreach (string result in new[] { "first", "second" })
                Number(20, Shape(document, result).Operands[1].Steps.Last().Values[0], "Each consumer uses the new terminal");
            Number(20, Shape(document, "dependent:Shift:1").Steps[1].Values[0], "Dependent copy follows the source");
            var rotated = Derive(document, shift.Text, shift.Name, "Rotate", 0, 0, 0, 0, 0, 1, 90);
            Check(document.ResultBodies.Count() == 3 && !rotated.Text.Contains("AddSolid(cutter)") &&
                Shape(document, "first").Operands[1].Steps.Last().Operation == "Rotate",
                "Rotating a consumed copy duplicated geometry or lost its consumer.");
            var clone = Derive(document, rotated.Text, rotated.Name, "Clone");
            Check(document.ResultBodies.Count() == 4 && clone.Text.Contains("AddSolid(" + clone.Name + ")") &&
                !clone.Text.Contains("AddSolid(cutter)") && clone.Text.Contains("Subtract(a, cutter)") &&
                clone.Text.Contains("Subtract(b, cutter)"), "Copying the operand did not publish exactly one new independent body.");
        }

        private static LuaConstructionDocument.Change Subtract(LuaConstructionDocument document, string source, Guid a, Guid b)
        {
            var change = document.PrepareEdit(new ConstructionEditRequest(source, LuaPrimitiveSignatures.SubtractOperation,
                null, Array.Empty<double>(), Array.Empty<StyleParameterOption>(), operands: new[] { a, b }), out var error);
            Check(change != null, error ?? "Subtraction preparation failed.");
            return change;
        }
    }
}
