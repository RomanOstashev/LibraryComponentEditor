using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static int Main()
        {
            var checks = new (string Name, Action Run)[]
            {
                ("formulas and rejected trials", FormulasAndRejectedTrials),
                ("declaration and evaluation order", DeclarationAndEvaluationOrder),
                ("Lua and JSON save/reopen", SaveAndReopen),
                ("copy, shift and rotate", CopyShiftRotate),
                ("branch with multiple consumers", MultipleConsumers)
            };
            int failures = 0;
            foreach (var check in checks)
            {
                try
                {
                    check.Run();
                    Console.WriteLine($"PASS: {check.Name}");
                }
                catch (Exception error)
                {
                    failures++;
                    Console.Error.WriteLine($"FAIL: {check.Name}: {error}");
                }
            }

            Console.WriteLine($"Logic checks: {checks.Length - failures}/{checks.Length} passed.");
            return failures == 0 ? 0 : 1;
        }

        private static void FormulasAndRejectedTrials()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                var document = fixture.Open();
                Number(10, Shape(document, "body").Values[0], "Default formula width");
                Check(document.TrySetTrials(Trial(300), out var diagnostic), diagnostic ?? "Valid trial was rejected.");
                Number(5, Shape(document, "body").Values[0], "Trial formula width");
                Check(!document.TrySetTrials(Trial(100), out diagnostic) && diagnostic?.Contains("Деление на ноль") == true,
                    "An in-range trial that divides by zero must report the formula error: " + diagnostic);
                Number(5, Shape(document, "body").Values[0], "Last valid geometry after division by zero");
                Check(!document.TrySetTrials(Trial(401), out diagnostic) && diagnostic?.Contains("диапазон") == true,
                    "An out-of-range trial must report the range: " + diagnostic);
                Number(5, Shape(document, "body").Values[0], "Last valid geometry after out-of-range trial");
                Check(document.TrialActive, "Rejected trials turned off the previous preview.");
                Check(fixture.Template.Script == File.ReadAllText(fixture.Template.ScriptPath) &&
                    fixture.Template.Parameters == File.ReadAllText(fixture.Template.ParametersPath), "Trial changed a source file.");

                Check(document.TrySetTrials(null, out _), "Resetting the trial failed.");
                Number(10, Shape(document, "body").Values[0], "Default geometry after reset");
                string invalidFormula = fixture.Template.Script.Replace("1000 / (width - 100)", "1000 / 0");
                document.Refresh(invalidFormula, fixture.Parser.Analyze(invalidFormula));
                Check(document.Status.Contains("Деление на ноль") && !document.IsCurrent(invalidFormula),
                    "A broken working formula was accepted: " + document.Status);
                Number(10, Shape(document, "body").Values[0], "Last valid geometry after invalid source");
            }
        }

        private static IReadOnlyDictionary<(string Group, string Name), double> Trial(double width) =>
            new Dictionary<(string Group, string Name), double> { [("Dimensions", "Width")] = width };

        private static void DeclarationAndEvaluationOrder()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                var document = fixture.Open();
                var nodes = document.Model.Nodes;
                var evaluation = document.Model.EvaluationOrder;
                var names = new[] { "width", "body", "spare", "unrelated" };
                Check(nodes.Select(node => node.Name).SequenceEqual(names),
                    "The display model no longer preserves Lua declaration order.");
                Check(evaluation.Select(node => node.Name).OrderBy(name => name).SequenceEqual(names.OrderBy(name => name)) &&
                    Before(evaluation.Select(node => node.Name).ToArray(), "width", "body"),
                    "Evaluation lost a construction or ran a consumer before its input.");
                Check(nodes.Single(node => node.Name == "body").Inputs.Any(input => input.NodeId == Id(document, "width")),
                    "The formula has no dependency on width.");
                // An independent node can precede the dependent node in the evaluation order.
                Check(!evaluation.Select(node => node.Name).SequenceEqual(names),
                    "This fixture must exercise two different orders, not two copies of the declaration order.");
            }
        }

        private static bool Before(string[] names, string first, string second)
        {
            int earlier = Array.IndexOf(names, first);
            return earlier >= 0 && earlier < Array.IndexOf(names, second);
        }

        private static void SaveAndReopen()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                var document = fixture.Open();
                var source = fixture.Template.Script;
                var edit = document.PrepareArgumentLiteral(source, Id(document, "body"), 1, 24, out var diagnostic);
                Check(edit != null, "Could not edit only the second block dimension: " + diagnostic);
                Check(edit.Text == source.Replace(", 20, 30)", ", 24, 30)"), "The Lua edit changed other text.");
                var script = new TemplateScriptEdit(fixture.Template.ScriptPath, source, edit.Text);
                ParametersDocument.Update(fixture.Template.ParametersPath, root =>
                {
                    var parameter = root.Element("styleParameters").Element("item").Element("params").Element("item");
                    ParametersDocument.SetField(parameter, "default", "250", "number");
                    return parameter;
                }, null, script);

                document = fixture.Open();
                Check(fixture.Template.Metadata.DefaultName == "Logic fixture" &&
                    (string)ParametersDocument.ReadSource(fixture.Template.Parameters).Element("fixtureMetadata")
                        .Element("preserve") == "unrelated", "The JSON update changed unrelated fields.");
                Check(fixture.Template.Script == edit.Text, "Saved Lua differed after reopening.");
                var body = Shape(document, "body");
                Number(1000.0 / 150, body.Values[0], "Reopened formula with edited JSON default");
                Number(24, body.Values[1], "Reopened literal dimension");
            }
        }

        private static Guid Id(LuaConstructionDocument document, string name) =>
            document.FindConstruction(name) ?? throw new InvalidOperationException($"Missing construction '{name}'.");

        private static SolidRecipe Shape(LuaConstructionDocument document, string name)
        {
            var match = document.ResultBodies.SingleOrDefault(body => body.Id == Id(document, name)).Shape;
            return match ?? throw new InvalidOperationException($"Missing published body '{name}'.");
        }

        private static void Check(bool success, string message)
        {
            if (!success)
                throw new InvalidOperationException(message);
        }

        private static void Number(double expected, double actual, string field) =>
            Check(!double.IsNaN(actual) && Math.Abs(expected - actual) < 0.000001,
                $"{field}: expected {expected:R}, got {actual:R}.");

        private sealed class Fixture : IDisposable
        {
            private readonly string _directory = Path.Combine(Path.GetTempPath(), "LCE-logic-" + Guid.NewGuid().ToString("N"));
            internal LuaDiagnostics Parser { get; } = new LuaDiagnostics();
            internal StyleTemplate Template { get; private set; }

            internal Fixture(string lua)
            {
                Directory.CreateDirectory(_directory);
                try
                {
                    string fixtures = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures");
                    File.Copy(Path.Combine(fixtures, "parameters.json"), Path.Combine(_directory, "parameters.json"));
                    File.Copy(Path.Combine(fixtures, lua), Path.Combine(_directory, "script.lua"));
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            internal LuaConstructionDocument Open()
            {
                Template = StyleTemplateFiles.Load(_directory);
                var document = new LuaConstructionDocument(Parser);
                document.SetParameterValues(StyleParameterValues.Read(Template.Parameters));
                document.Refresh(Template.Script, Parser.Analyze(Template.Script));
                Check(document.IsCurrent(Template.Script), "Could not reopen the fixture: " + document.Status);
                return document;
            }

            public void Dispose()
            {
                Parser.Dispose();
                Directory.Delete(_directory, recursive: true);
            }
        }
    }
}
