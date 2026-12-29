using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.StyleContext;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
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

        private static void LuaIntegerFormulaPrecision()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                var document = fixture.Open();
                const string publish = "\nlocal body=CreateBlock(width,100,100)\nlocal g=ModelGeometry()\ng:AddSolid(body)\nStyle.SetDetailedGeometry(g)";
                foreach (string expression in new[] {
                    "100 + ((9007199254740992 + 1) - 9007199254740992)",
                    "100 + (9007199254740993 - 9007199254740992)",
                    "100 + ((math.max(9007199254740992, 1e20) - 1e20) + (math.min(9007199254740992, 1e20) + 1))"
                })
                {
                    string source = "local width = " + expression + publish;
                    document.Refresh(source, fixture.Parser.Analyze(source));
                    Check(!document.IsCurrent(source) && document.Status.Contains("точно представить"),
                        "A nonrepresentable Lua integer silently rounded: " + expression + " (" + document.Status + ")");
                }
                foreach (var (expression, width) in new[] {
                    ("100 + (-7 // 3)", 97d),
                    ("100 + (-7 % 3)", 102d),
                    ("100 + (-7.0 % 3.0)", 102d),
                    ("100 + (7.0 % -3.0)", 98d),
                    ("100 + (1.0 % 0.1)", 100.1d),
                    ("100 + (1e20 % 3.0)", 101d),
                    ("100 + (0x8000000000000000 + 0x8000000000000000)", 100d),
                    ("100 + ((9007199254740992.0 + 1) - 9007199254740992.0)", 100d)
                })
                {
                    string source = "local width = " + expression + publish;
                    document.Refresh(source, fixture.Parser.Analyze(source));
                    Check(document.IsCurrent(source), "A correctly evaluable formula was rejected: " + document.Status);
                    Number(width, Shape(document, "body").Values[0], expression);
                }
            }
        }

        private static void TrialsRevalidateOnModelChange()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                var document = fixture.Open();
                Check(document.TrySetTrials(Trial(300), out _), "Initial trial was rejected.");
                var parameters = ParametersDocument.ReadSource(fixture.Template.Parameters);
                var width = parameters.Element("styleParameters").Element("item").Element("params").Element("item");
                ParametersDocument.SetField(width, "max", "250", "number");
                using (var output = new MemoryStream())
                {
                    using (var writer = ParametersDocument.CreateWriter(output))
                        parameters.WriteTo(writer);
                    output.Position = 0;
                    using (var reader = new StreamReader(output))
                        document.SetParameterValues(StyleParameterValues.Read(reader.ReadToEnd()));
                }
                Check(!document.TrialActive && document.TrialRevalidationError?.Contains("диапазон") == true,
                    "A trial invalid under the new constraints was still active.");
                Number(10, Shape(document, "body").Values[0], "Default after range change");

                document.SetParameterValues(StyleParameterValues.Read(fixture.Template.Parameters));
                Check(document.TrySetTrials(Trial(300), out _), "Restored trial was rejected.");
                string revised = fixture.Template.Script.Replace("1000 / (width - 100)", "1000 / ((width - 300) * (width - 300))");
                document.Refresh(revised, fixture.Parser.Analyze(revised));
                Check(document.IsCurrent(revised) && !document.TrialActive
                    && document.TrialRevalidationError?.Contains("Деление на ноль") == true,
                    "A previously valid trial hid valid default geometry after a formula edit.");
                Number(0.1, Shape(document, "body").Values[0], "Default after formula change");
                Check(fixture.Template.Script == File.ReadAllText(fixture.Template.ScriptPath) &&
                    fixture.Template.Parameters == File.ReadAllText(fixture.Template.ParametersPath), "Revalidating trials wrote source.");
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

        private static void ObjectTypeInLuaHeader()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                var document = fixture.Open();
                var source = fixture.Template.Script;
                var lighting = RengaObjectType.All.Single(type => type.Id == "LightingFixture");
                Check(LuaObjectTypeHeader.Read(source) == RengaObjectType.Default, "A legacy script lost its default context.");
                var header = "-- LCE: RengaObjectType=LightingFixture" + LuaTextEdits.NewlineFor(source);
                string script = LuaObjectTypeHeader.Write(source, lighting);
                Check(script == header + source && LuaObjectTypeHeader.Read(script) == lighting, "The header did not preserve the Lua source.");
                var analysis = fixture.Parser.Analyze(script);
                Check(analysis.Diagnostic == null, "A header is not a valid Lua comment: " + analysis.Diagnostic);
                document.Refresh(script, analysis);
                Number(10, Shape(document, "body").Values[0], "Width with the type header present");
                Check(LuaObjectTypeHeader.Write(script, RengaObjectType.Default) == header.Replace("LightingFixture", "Equipment") + source,
                    "Updating a header changed or duplicated the Lua source.");
            }
        }

        private static void StaticPresentationCalls()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                var direct = fixture.Parser.Analyze(@"
(Style[""SetSymbolGeometry""])(ModelGeometry());
(Style).SetSymbolicGeometry(ModelGeometry());
(Style)[('SetInsulationSkeleton')](ModelGeometry());");
                Check(direct.Diagnostic == null && direct.UsedStyleFeatures ==
                    (StyleFeatures.Symbol | StyleFeatures.Conditional | StyleFeatures.Insulation),
                    "A direct dot or string-index presentation call was missed.");
                var shadowed = fixture.Parser.Analyze(@"
local shadowText = 'Style.SetSymbolGeometry()'
-- Style.SetSymbolicGeometry(ModelGeometry())
local Style = {}
Style[""SetInsulationSkeleton""](ModelGeometry())");
                Check(shadowed.Diagnostic == null && shadowed.UsedStyleFeatures == StyleFeatures.None,
                    "A local Style table, comment or string was mistaken for a presentation call.");
                var assigned = fixture.Parser.Analyze(@"
Style.SomeFlag = true
Style[1] = true
Style.SetSymbolGeometry(ModelGeometry())
Style.SetSymbolGeometry = function() end
Style['SetSymbolGeometry'](ModelGeometry())
Style.SetInsulationSkeleton = function() end
Style.SetInsulationSkeleton(ModelGeometry())");
                Check(assigned.Diagnostic == null && assigned.UsedStyleFeatures == StyleFeatures.Symbol,
                    "An unrelated assignment or later override hid a genuine call, or an earlier override was counted.");
                var declared = fixture.Parser.Analyze(@"
function Style.SetSymbolGeometry(g) end
Style.SetSymbolGeometry(ModelGeometry())
function Style:SetInsulationSkeleton(g) end
Style.SetInsulationSkeleton(ModelGeometry())
function Style.Nested.SetSymbolicGeometry(g) end
Style.SetSymbolicGeometry(ModelGeometry())");
                Check(declared.Diagnostic == null && declared.UsedStyleFeatures == StyleFeatures.Conditional,
                    "Qualified function declarations were not treated as writes to their exact target.");
            }
        }

        private static void ObjectTypeHeaderPreservesEncoding()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                var lighting = RengaObjectType.All.Single(type => type.Id == "LightingFixture");
                fixture.Open();
                string path = fixture.Template.ScriptPath;
                const string before = "-- Заголовок\r\nlocal value = 40";
                string after = LuaObjectTypeHeader.Write(before, lighting);
                foreach (var encoding in new Encoding[] { new UTF8Encoding(false), new UTF8Encoding(true), Encoding.Unicode })
                {
                    File.WriteAllText(path, before, encoding);
                    AtomicFile.ReplaceScriptText(path, before, after);
                    Check(File.ReadAllBytes(path).SequenceEqual(encoding.GetPreamble().Concat(encoding.GetBytes(after))),
                        "Changing the object type changed the script encoding or bytes below the header.");
                    AtomicFile.ReplaceScriptText(path, after, before);
                    Check(File.ReadAllBytes(path).SequenceEqual(encoding.GetPreamble().Concat(encoding.GetBytes(before))),
                        "Undo did not restore the script bytes.");
                }

                File.WriteAllText(path, before);
                using (File.OpenRead(path))
                {
                    try
                    {
                        AtomicFile.ReplaceScriptText(path, before, after);
                        throw new InvalidOperationException("Replacing a locked Lua source succeeded.");
                    }
                    catch (IOException)
                    {
                        Check(File.ReadAllText(path) == before, "A failed replacement changed the locked Lua source.");
                        Check(!Directory.EnumerateFiles(Path.GetDirectoryName(path), ".lce-*.tmp").Any(),
                            "A failed replacement left a staging file.");
                    }
                }

                var unsupported = new byte[] { 45, 45, 32, 0xC0, 13, 10 };
                File.WriteAllBytes(path, unsupported);
                string lossy = File.ReadAllText(path);
                try
                {
                    AtomicFile.ReplaceScriptText(path, lossy, LuaObjectTypeHeader.Write(lossy, lighting));
                    throw new InvalidOperationException("Saving a header accepted a source with unknown encoding.");
                }
                catch (IOException error) when (error.InnerException is DecoderFallbackException)
                {
                    Check(File.ReadAllBytes(path).SequenceEqual(unsupported), "A rejected header change rewrote the original bytes.");
                }
            }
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
    }
}
