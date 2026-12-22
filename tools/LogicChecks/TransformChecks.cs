using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void CopyShiftRotate()
        {
            using (var fixture = new Fixture("transforms.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                var copy = Derive(document, original, "seed", LuaPrimitiveSignatures.CloneOperation);
                var shift = Derive(document, copy.Text, copy.Name, LuaPrimitiveSignatures.ShiftOperation, 0, 100, 0);
                var rotate = Derive(document, shift.Text, shift.Name, LuaPrimitiveSignatures.RotateOperation, 0, 0, 0, 0, 0, 1, 90);

                string stripped = string.Join("\n", rotate.Text.Split('\n')
                    .Where(line => !line.StartsWith($"local {copy.Name} =", StringComparison.Ordinal) &&
                        line.TrimEnd('\r') != $"geometry:AddSolid({copy.Name})"));
                Check(stripped == original, "Copy/shift/rotate rewrote unrelated declarations, comments or whitespace.");
                document = fixture.SaveScriptAndReopen(original, rotate.Text);
                Check(document.Model.GetNode(Id(document, shift.Name)).Arguments.Count == 0, "Literal shift must not publish dummy coordinate arguments.");

                var sequence = new[] { (Child: copy.Name, Input: "seed"), (Child: shift.Name, Input: copy.Name),
                    (Child: rotate.Name, Input: shift.Name) };
                foreach (var link in sequence)
                    Check(document.Model.GetNode(Id(document, link.Child)).Inputs[0].NodeId == Id(document, link.Input),
                        $"Reopening lost the link from {link.Child} to {link.Input}.");

                var result = Shape(document, rotate.Name);
                Check(result.Steps.Select(step => step.Operation).SequenceEqual(new[] { "Shift", "Rotate" }),
                    "The reopened geometry lost or reordered its transforms.");
                Number(100, result.Steps[0].Values[1], "Y shift");
                Number(90, result.Steps[1].Values[6], "Rotation in degrees");
                Check(document.ResultBodies.Count() == 2 && Shape(document, "seed").Steps.Count == 0,
                    "The original was moved or a duplicate result was published.");
            }
        }

        private static void MultipleConsumers()
        {
            using (var fixture = new Fixture("branches.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                Check(document.Model.GetDependents(Id(document, "seed")).Select(node => node.Name)
                    .OrderBy(name => name).SequenceEqual(new[] { "left", "right" }), "Fixture is missing a branch.");

                var change = Derive(document, original, "seed", LuaPrimitiveSignatures.ShiftOperation, 0, 100, 0);
                string declaration = $"local {change.Name} = seed:Shift(0, 100, 0)";
                string publication = $"geometry:AddSolid({change.Name}) -- keep publication";
                int left = change.Text.IndexOf("local left = seed:Clone()", StringComparison.Ordinal);
                int right = change.Text.IndexOf("local right = seed:Clone()", StringComparison.Ordinal);
                int action = change.Text.IndexOf(declaration, StringComparison.Ordinal);
                Check(left >= 0 && right >= 0 && action > left && action > right,
                    "An in-place shift changed the operand before its other consumers could use it.");
                string stripped = string.Join("\n", change.Text.Split('\n')
                    .Where(line => line.TrimEnd('\r') != declaration))
                    .Replace(publication, "geometry:AddSolid(seed) -- keep publication");
                Check(stripped == original, "Transforming the shared body rewrote unrelated code.");

                document = fixture.SaveScriptAndReopen(original, change.Text);
                Check(document.ResultBodies.Count() == 3 && Shape(document, "left").Steps.Count == 0 &&
                    Shape(document, "right").Steps.Count == 0, "One of the other branches moved or vanished.");
                Number(100, Shape(document, change.Name).Steps.Single().Values[1], "Only the published replacement moves");
            }
        }

        private static LuaConstructionDocument.Change Derive(LuaConstructionDocument document, string source,
            string input, string operation, params double[] values)
        {
            var request = new ConstructionEditRequest(source, operation, null, values, new StyleParameterOption[values.Length],
                inputId: Id(document, input));
            var change = document.PrepareEdit(request, out var diagnostic);
            Check(change != null, $"Could not {operation} '{input}': {diagnostic}");
            document.Accept(change);
            return change;
        }
    }
}
