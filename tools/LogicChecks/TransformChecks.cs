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

        private static void ScaleRoundTrip()
        {
            using (var fixture = new Fixture("transforms.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                string scale = LuaPrimitiveSignatures.ScaleOperation;
                var seed = Id(document, "seed");
                foreach (double invalid in new[] { 0d, -1, double.NaN, double.PositiveInfinity })
                    Check(document.PrepareEdit(new ConstructionEditRequest(original, scale, null,
                        new[] { 5d, 0, 0, invalid, 1, 1 }, new StyleParameterOption[6], inputId: seed), out _) == null,
                        "Invalid factor accepted.");
                var copy = Derive(document, original, "seed", LuaPrimitiveSignatures.CloneOperation);
                var shifted = Derive(document, copy.Text, copy.Name, LuaPrimitiveSignatures.ShiftOperation, 20, 0, 0);
                var scaled = Derive(document, shifted.Text, shifted.Name, scale, 25, 0, 0, 2, 1, 1);
                Check(scaled.Text.Contains(":Shift(20, 0, 0):Scale(Point3D(25, 0, 0), 2, 1, 1)") &&
                    scaled.Text.Contains("local seed = CreateBlock(10, 20, 30) -- keep seed") &&
                    scaled.Text.Contains("local unrelated = 17"), "Incorrect STDL signature or rewritten neighboring code.");
                document = fixture.SaveScriptAndReopen(original, scaled.Text);
                var result = Shape(document, scaled.Name);
                Check(result.Values.Take(3).SequenceEqual(new[] { 10d, 20, 30 }) &&
                    result.Steps.Select(step => step.Operation).SequenceEqual(new[] { "Shift", "Scale" }) &&
                    document.ResultBodies.Count() == 2 && Shape(document, "seed").Steps.Count == 0,
                    "Scale changed primitive dimensions, order, original clone or publication.");
                Number(25, result.Steps[1].Values[0], "Fixed point X");
                Number(2, result.Steps[1].Values[3], "Factor X");
                var basisSource = "local basis = Placement3D(Point3D(0,0,0), Vector3D(0,0,1), Vector3D(1,0,0))\n" + original;
                document = fixture.SaveScriptAndReopen(scaled.Text, basisSource);
                Check(!document.CanDerive(basisSource, Id(document, "basis"), scale), "Scale was offered for an auxiliary basis.");
                CheckUnsupportedSolidMutations(fixture.Parser);

            }
        }

        private static void CheckUnsupportedSolidMutations(LuaDiagnostics parser)
        {
            const string body = "local body = CreateBlock(100,100,100)";
            const string publication = "\nlocal geometry = ModelGeometry()\ngeometry:AddSolid(body)\nStyle.SetDetailedGeometry(geometry)\n";
            const string scale = ":Scale(Point3D(0,0,0),2,1,1)";
            foreach (string mutation in new[]
            {
                "body" + scale,
                "do end; body" + scale,
                "(body)" + scale,
                "local alias = body; alias" + scale,
                "local function mutate() body" + scale + " end; mutate()",
                "local function mutate() local alias = body; alias" + scale + " end; local invoke = mutate; invoke()",
                "do end; local mutate = function() body" + scale + " end; mutate()",
                "(function() body" + scale + " end)()",
                "body:Shift(10,0,0)",
                "body:Rotate(Axis3D(Point3D(0,0,0),Vector3D(0,0,1)),math.rad(90))"
            })
            {
                var diagnostic = parser.Analyze(body + publication + ";" + mutation);
                Check(diagnostic.Diagnostic == null && diagnostic.VisualizationDiagnostic != null,
                    "Unknown mutation of published solid retained stale preview: " + mutation);
            }

            foreach (string harmless in new[]
            {
                "local utility = {Scale = function(self, x) return x*2 end}; utility:Scale(2)",
                "do local body = {Scale = function(self, x) return x end}; body:Scale(17) end",
                "local body = {Scale = function(self, x) return x end}; body:Scale(17)",
                "local function unused() body" + scale + " end",
                "local unused = function() body" + scale + " end",
                "local function unrelated(body) return body:Scale(17) end; unrelated({Scale=function(self,x) return x end})",
                "local same = body == body",
                "local bounds = body:GetAxisAlignedBoundingBox()"
            })
            {
                var analysis = parser.Analyze(body + publication + ";" + harmless);
                Check(analysis.Diagnostic == null && analysis.VisualizationDiagnostic == null && analysis.PublishedSolids?.Length == 1,
                    "Unrelated or read-only fragment disabled recognized geometry: " + harmless);
            }

            var supported = parser.Analyze(body + scale + publication);
            Check(supported.Diagnostic == null && supported.VisualizationDiagnostic == null && supported.PublishedSolids?.Length == 1,
                "The opaque-fragment guard blocked a recognized Scale declaration.");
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
