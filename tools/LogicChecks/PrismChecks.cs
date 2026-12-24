using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void PrismRoundTrip()
        {
            const string operation = LuaPrimitiveSignatures.PrismOperation;
            var triangle = new[] { 100d, -50, -50, 50, -50, 0, 50, 0, 0, 0 };
            var concave = new[] { 100d, -60, -40, 60, -40, 60, 40, 0, 0, -60, 40, 0, 0, 0 };
            var crossing = new[] { 100d, 0, 0, 100, 100, 0, 100, 100, 0, 0, 0, 0 };
            var degenerate = new[] { 100d, 0, 0, 10, 10, 20, 20, 0, 0, 0 };
            Check(PrismPolygon.TryCreate(triangle, out var tri, out _) && tri.Triangles.Length == 3, "Triangle triangulation failed.");
            Check(PrismPolygon.TryCreate(concave, out var poly, out _) && poly.Triangles.Length == 9, "Concave pentagon triangulation failed.");
            Check(!PrismPolygon.TryCreate(crossing, out _, out _) && !PrismPolygon.TryCreate(degenerate, out _, out _),
                "Crossing or degenerate base accepted.");
            var collapsed = (double[])triangle.Clone();
            collapsed[collapsed.Length - 3] = 1e20;
            Check(!PrismPolygon.TryCreate(collapsed, out _, out _), "Finite placement collapsed the prism base.");
            var distant = (double[])triangle.Clone();
            distant[distant.Length - 3] = 1000000;
            Check(PrismPolygon.TryCreate(distant, out _, out _), "Valid distant placement rejected.");
            Check(poly.Contains(0, -20) && !poly.Contains(0, 30), "Concave base was treated as its bounding box.");
            using (var fixture = new Fixture("transforms.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                ConstructionEditRequest Request(string source, Guid? target, double[] values, int[] map = null, string[] expressions = null) =>
                    new ConstructionEditRequest(source, operation, target, values, new StyleParameterOption[values.Length], expressions, prismVertexMap: map);
                foreach (var invalid in new[] { crossing, degenerate, collapsed })
                    Check(document.PrepareEdit(Request(original, null, invalid), out _) == null &&
                        document.IsCurrent(original), "Invalid polygon changed the model.");

                var created = document.PrepareEdit(Request(original, null, triangle), out string error);
                Check(created != null, error ?? "Triangle prism creation failed.");
                Check(created.Name == "prism_1" && created.Text.Contains("CreateRightPrism({ Point2D(-50, -50), Point2D(50, -50), Point2D(0, 50) }, 100)")
                    && created.Text.Contains("local unrelated = 17"), "Wrong STDL table or lost adjacent Lua.");
                document = fixture.SaveScriptAndReopen(original, created.Text);
                var id = Id(document, created.Name);
                Check(Shape(document, created.Name).Values.SequenceEqual(triangle), "Triangle failed round-trip.");

                // A new 4th and 5th vertex preserves old source expressions
                // by semantic mapping, not by their new row indexes.
                var expanded = document.PrepareEdit(Request(created.Text, id, concave, new[] { 0, 1, -1, -1, 2 }), out error);
                Check(expanded != null, error ?? "Five-point base change failed.");
                document = fixture.SaveScriptAndReopen(created.Text, expanded.Text);
                Check(Id(document, created.Name) == id || Shape(document, created.Name).Operation == operation,
                    "Reopening changed primitive identity.");
                Check(Shape(document, created.Name).Values.SequenceEqual(concave), "Pentagon failed round-trip.");
                var formulas = new string[concave.Length];
                formulas[0] = "Width*0.5";
                var formula = document.PrepareEdit(Request(expanded.Text, Id(document, created.Name), concave, expressions: formulas), out error);
                Check(formula != null, error ?? "Height formula failed.");
                document = fixture.SaveScriptAndReopen(expanded.Text, formula.Text);
                Check(document.TrySetTrials(Trial(300), out error), error ?? "Trial failed.");
                Number(150, Shape(document, created.Name).Values[0], "Trial prism height");
                Check(Shape(document, created.Name).Values.Skip(1).SequenceEqual(concave.Skip(1)), "Trial moved base.");
                Check(document.TrySetTrials(null, out _), "Trial reset failed.");

                var literalOverrides = new bool[concave.Length];
                literalOverrides[0] = true;
                var detached = document.PrepareEdit(new ConstructionEditRequest(formula.Text, operation,
                    Id(document, created.Name), concave, new StyleParameterOption[concave.Length],
                    literalOverrides: literalOverrides), out error);
                Check(detached != null && detached.Text.Contains("Point2D(-60, 40) }, 100)"),
                    error ?? "Explicit literal did not detach the equal-valued expression.");

                // Refuse to discard comments embedded in a table during structural edits.
                string withComment = expanded.Text.Replace("Point2D(-60, -40),", "Point2D(-60, -40), -- keep point comment\n");
                document.Refresh(withComment, fixture.Parser.Analyze(withComment));
                Check(document.PrepareEdit(Request(withComment, Id(document, created.Name), triangle, new[] { 0, 1, 4 }), out _) == null
                    && document.IsCurrent(withComment), "Topology edit removed a comment.");
                var manual = "local pts = { Point2D(0, 0), Point2D(100, 0), Point2D(0, 100) }\nlocal p = CreateRightPrism(pts,100)\nlocal g=ModelGeometry()\ng:AddSolid(p)\nStyle.SetDetailedGeometry(g)";
                Check(fixture.Parser.Analyze(manual).VisualizationDiagnostic != null, "Dynamic table misrepresented as a supported visual primitive.");
            }
        }
    }
}
