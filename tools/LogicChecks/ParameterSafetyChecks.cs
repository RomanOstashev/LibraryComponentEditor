using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void JsonCommitRechecksStagedVersion()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                fixture.Open();
                string path = fixture.Template.ParametersPath;
                string expected = File.ReadAllText(path);
                string staged = Path.Combine(Path.GetDirectoryName(path), "staged.json");
                File.WriteAllText(staged, "{\"metadata\":{}}");
                string external = expected + " ";
                File.WriteAllText(path, external);
                bool rejected = false;
                try { AtomicFile.CommitExpectedText(path, expected, staged); }
                catch (IOException) { rejected = true; }
                Check(rejected && File.ReadAllText(path) == external && File.Exists(staged),
                    "A staged JSON publication overwrote a newer external document.");
                AtomicFile.CommitExpectedText(path, external, staged);
                Check(File.ReadAllText(path) == "{\"metadata\":{}}" && !File.Exists(staged),
                    "Publication of a current, staged document failed.");
            }
        }

        private static void PairedSourcesAtCommit()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                fixture.Open();
                string json = fixture.Template.ParametersPath, lua = fixture.Template.ScriptPath;
                string parameters = File.ReadAllText(json), source = File.ReadAllText(lua);
                string updatedLua = source + "\n-- linked";
                string externalLua = source + "\n-- external";
                File.WriteAllText(lua, externalLua);
                var script = new TemplateScriptEdit(lua, source, updatedLua);
                bool rejected = false;
                try { AtomicFile.CommitLinkedParameters(json, parameters, parameters + " ", script); }
                catch (IOException) { rejected = true; }
                Check(rejected && File.ReadAllText(lua) == externalLua && File.ReadAllText(json) == parameters,
                    "The JSON publication ignored a change to the linked Lua after its first commit.");

                File.WriteAllText(lua, source);
                File.WriteAllText(json, parameters + " ");
                rejected = false;
                try { AtomicFile.ReplaceScriptWithParametersSnapshot(lua, source, updatedLua, json, parameters); }
                catch (IOException) { rejected = true; }
                Check(rejected && File.ReadAllText(lua) == source && File.ReadAllText(json) == parameters + " ",
                    "A Lua-only modeling commit accepted a changed parameter snapshot.");
                AtomicFile.ReplaceScriptWithParametersSnapshot(lua, source, updatedLua, json, parameters + " ");
                Check(File.ReadAllText(lua) == updatedLua && File.ReadAllText(json) == parameters + " ",
                    "A valid paired snapshot was not accepted.");
            }
        }

        private static void ExactIntegerTrials()
        {
            const string json = @"{""styleParameters"":[{""name"":""IntegerGroup"",""params"":["
                + @"{""name"":""Upper"",""type"":""Integer"",""default"":9007199254740994,""max"":9007199254740995},"
                + @"{""name"":""Lower"",""type"":""Integer"",""default"":9007199254740994,""min"":9007199254740993},"
                + @"{""name"":""Unrepresentable"",""type"":""Integer"",""default"":9007199254740993,""min"":9007199254740993,""max"":9007199254740993}]}]}";
            var values = StyleParameterValues.Read(json);
            var upper = values.FindOption("IntegerGroup", "Upper", true);
            var lower = values.FindOption("IntegerGroup", "Lower", true);
            Check(upper != null && lower != null, "Exact integer fixture did not load.");
            Check(!values.TryGet("IntegerGroup", "Unrepresentable", out _, out _, out var diagnostic)
                && diagnostic.Contains("точно представить") && values.FindOption("IntegerGroup", "Unrepresentable", true) == null,
                "An integer default was silently rounded outside its exact domain.");
            Check(upper.FormatValue("G10") == "9007199254740994" && upper.ChoiceValue.StartsWith("9007199254740994"),
                "A representable integer default was rounded by display formatting.");
            Check(values.IsTrialValueValid(upper, 9007199254740994d) && !values.IsTrialValueValid(upper, 9007199254740996d),
                "A rounded upper bound accepted a trial beyond its exact maximum.");
            Check(values.IsTrialValueValid(lower, 9007199254740994d) && !values.IsTrialValueValid(lower, 9007199254740992d),
                "An integer lower bound or valid endpoint failed.");
            foreach (string input in new[] { "9007199254740993", "9223372036854775807", "1.5", "1e-1" })
                Check(!NumberInput.TryReadExactInteger(input, out _), "Integer trial silently rounded: " + input);
            foreach (string input in new[] { "9007199254740994", "-9223372036854775808", "1.0", "1e3" })
                Check(NumberInput.TryReadExactInteger(input, out _), "A representable integer trial was rejected: " + input);
        }

        private static void AmbiguousParameterGroups()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                fixture.Open();
                string path = fixture.Template.ParametersPath;
                ParametersDocument.Update(path, root =>
                {
                    var groups = root.Element("styleParameters");
                    var a = groups.Elements("item").First();
                    var b = new XElement(a);
                    ParametersDocument.SetField(a, "text", "First");
                    ParametersDocument.SetField(b, "text", "Second");
                    groups.Add(b);
                    return root;
                }, null);
                string before = File.ReadAllText(path);
                var catalog = StyleEntryCatalog.Load(path, StyleEntryKind.ParameterGroups);
                var parent = catalog.RootEntries.Single(entry => entry.Text == "Second");
                var parameter = StyleEntryCatalog.Parameters(parent).First();
                var draft = StyleEntry.CreateDraft(parameter, parameter.Name, "Changed");
                foreach (Func<StyleEntryCatalog, StyleEntry> change in new Func<StyleEntryCatalog, StyleEntry>[] {
                    current => current.Save(parent, parameter, new XElement(draft)),
                    current => current.Duplicate(parent, parameter),
                    current => { current.Delete(parent, parameter); return null; }
                })
                {
                    bool rejected = false;
                    try { StyleEntryCatalog.Update(path, StyleEntryKind.ParameterGroups, change, null); }
                    catch (IOException) { rejected = true; }
                    Check(rejected && File.ReadAllText(path) == before,
                        "A command addressed the wrong group among duplicate technical names.");
                }
            }
        }

        private static void UnresolvedParameterReferences()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                const string valid = "\nlocal body=CreateBlock(100, 100, 100)\nlocal g=ModelGeometry()\ng:AddSolid(body)\nStyle.SetDetailedGeometry(g)";
                foreach (string access in new[] {
                    "local key='Width'; local w=Style.GetParameterValues()['Dimensions'][key]",
                    "local p=Style.GetParameterValues(); local key='Width'; local w=p.Dimensions[key]",
                    "local p=Style.GetParameterValues(); local key='Width'; local dims=p.Dimensions; local w=dims[key]",
                    "local get=Style.GetParameter; local w=get('Dimensions','Width')",
                    "local S=_G.Style; local w=S.GetParameter('Dimensions','Width'):GetValue()",
                    "local S=_ENV.Style; local w=S.GetParameter('Dimensions','Width'):GetValue()",
                    "local p=Style.GetParameterValues(); local function readAll(x) return x.Dimensions.Width end; local w=readAll(p)",
                    "local dims=Style.GetParameterValues().Dimensions; local w=Style.GetParameter('Dimensions', key)"
                })
                {
                    var source = access.StartsWith("local S=", StringComparison.Ordinal) ? access : access + valid;
                    var analysis = fixture.Parser.Analyze(source);
                    Check(analysis.Diagnostic == null && analysis.VisualizationDiagnostic == null,
                        "The opaque reference fixture must remain saveable and preview independent geometry: " + access);
                    foreach (string replacement in new[] { "NewWidth", null })
                    {
                        bool blocked = false;
                        try { LuaParameterEdit.Apply(source, analysis, "Dimensions", "Width", replacement); }
                        catch (IOException) { blocked = true; }
                        Check(blocked, "A dynamic or escaped parameter reference was not protected: " + access);
                    }
                }
                string knownGroup = "local key='Width'; local w=Style.GetParameterValues()['Dimensions'][key]\nlocal d=Style.GetParameter('Other','Depth'):GetValue()" + valid;
                var knownAnalysis = fixture.Parser.Analyze(knownGroup);
                Check(LuaParameterEdit.Apply(knownGroup, knownAnalysis, "Other", "Depth", "NewDepth").Contains("NewDepth"),
                    "A dynamic reference in a known separate group blocked an unrelated static edit.");
                string harmless = "local Style={GetParameter=function() end}; local x=Style.GetParameter('Dimensions','Width')";
                Check(LuaParameterEdit.Apply(harmless, fixture.Parser.Analyze(harmless), "Dimensions", "Width", null) == harmless,
                    "An unrelated local Style table was mistaken for a STDL parameter reference.");
            }
        }
    }
}
