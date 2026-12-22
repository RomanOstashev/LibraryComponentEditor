using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void OutdoorUnitRoundTrip()
        {
            using (var fixture = new Fixture("OutdoorUnit/script.lua", "OutdoorUnit/parameters.json"))
            {
                var document = fixture.Open();
                string json = fixture.Template.Parameters;
                string script = fixture.Template.Script;
                Check(fixture.Parser.Analyze(script).PublishedSolids?.Length == 2, "Both bodies must be explicitly published.");
                CheckOutdoorConnection(document, script);
                CheckOutdoorUnit(document, 800, 40);
                CheckOutdoorUnitTrial(document, 1000, 50);
                Check(File.ReadAllText(fixture.Template.ParametersPath) == json &&
                    File.ReadAllText(fixture.Template.ScriptPath) == script, "A trial changed the saved template.");
                Check(document.TrySetTrials(null, out _), "Could not reset the size trial.");
                CheckOutdoorUnit(document, 800, 40);

                string edited = script.Replace("diameter / 2, 100", "diameter * 0.5, 100");
                Check(edited != script, "The manual Lua edit did not change the radius formula.");
                document = fixture.SaveScriptAndReopen(script, edited);
                Check(fixture.Template.Script == edited && fixture.Template.Parameters == json, "Save/reopen changed other template data.");
                CheckOutdoorConnection(document, edited);
                CheckOutdoorUnit(document, 800, 40);
                CheckOutdoorUnitTrial(document, 1000, 50);
            }
        }

        private static void CheckOutdoorConnection(LuaConstructionDocument document, string source)
        {
            var fitting = document.ReadPipeConnection(source, "Pipe", out string error);
            Check(error == null && fitting.Type == "Flange" && document.GetPipeArguments("Pipe")
                .Any(argument => argument.ParameterPath == "Dimensions.Diameter"),
                error ?? "Pipe lost its flange or nominal diameter binding.");
            var control = document.ReadPipeConnection(source, "Control", out error);
            Check(error == null && control.Type == null, "Control accidentally acquired a pipe connection.");
        }

        private static void CheckOutdoorUnitTrial(LuaConstructionDocument document, double width, double diameter)
        {
            var trial = new Dictionary<(string Group, string Name), double>
            {
                [("Dimensions", "Width")] = width,
                [("Dimensions", "Diameter")] = diameter
            };
            Check(document.TrySetTrials(trial, out string error), error ?? "Could not apply the two-size trial.");
            CheckOutdoorUnit(document, width, diameter);
        }

        private static void CheckOutdoorUnit(LuaConstructionDocument document, double width, double diameter)
        {
            Check(document.ResultBodies.Count() == 2, "The housing or nozzle disappeared.");
            var housing = Shape(document, "housing").Values;
            var nozzle = Shape(document, "nozzle").Values;
            Number(width, housing[0], "Housing width");
            Number(300, housing[1], "Housing depth");
            Number(500, housing[2], "Housing height");
            Number(diameter / 2, nozzle[0], "Nozzle radius");
            Number(100, nozzle[1], "Nozzle length");
            Number(-width / 4, nozzle[2], "Nozzle origin X");
            Number(0, nozzle[3], "Nozzle origin Y");
            Number(500, nozzle[4], "Nozzle bottom at housing top");

            Check(document.PlacedPortNames.OrderBy(name => name).SequenceEqual(new[] { "Control", "Pipe" }),
                "The two independent ports were not read.");
            CheckPortFrame(document, "Control", width / 2, 0, 250, 1, 0, 0, 0, 1, 0);
            CheckPortFrame(document, "Pipe", -width / 4, 0, 600, 0, 0, 1, 1, 0, 0);
        }

        private static void CheckPortFrame(LuaConstructionDocument document, string name, params double[] expected)
        {
            var actual = document.GetPortPreview(name);
            Check(actual != null && actual.Length == expected.Length, $"Missing frame for {name}.");
            for (int i = 0; i < expected.Length; i++)
                Number(expected[i], actual[i], $"{name} frame component {i}");
        }
    }
}
