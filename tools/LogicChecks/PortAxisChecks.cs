using System.IO;
using System.Linq;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void ReversePortAxisRoundTrip()
        {
            using (var fixture = new Fixture("ports.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                string json = File.ReadAllText(fixture.Template.ParametersPath);
                Check(!document.CanReversePortAxis(original, "Control")
                    && document.PreparePortAxisReversal(original, "Control", out _) == null,
                    "An unplaced port allowed reversal.");

                string placed = original + "\nStyle.GetPort(\"Control\"):SetPlacement(Placement3D(Point3D(bodyWidth / 2, 20, 30), Vector3D(bodyWidth / bodyWidth, 2, 0), Vector3D(-2, 1, 0)))\n"
                    + "Style.GetPort(\"Control\"):SetPipeParameters(PipeConnectorType.Flange, 50)\n";
                document = fixture.SaveScriptAndReopen(original, placed);
                var before = document.GetPortPreview("Control");
                Check(before != null && document.CanReversePortAxis(placed, "Control"), "Valid placement cannot be reversed.");
                var reversed = document.PreparePortAxisReversal(placed, "Control", out var error);
                Check(reversed != null, error ?? "Port reversal failed.");
                Check(reversed.Text == placed.Replace("Vector3D(bodyWidth / bodyWidth, 2, 0)", "Vector3D(-(bodyWidth / bodyWidth), -2, 0)"),
                    "Reversal altered a formula, the origin, the X axis, or unrelated Lua.");
                document = fixture.SaveScriptAndReopen(placed, reversed.Text);
                var after = document.GetPortPreview("Control");
                for (int i = 0; i < before.Length; i++)
                    Number(i >= 3 && i < 6 ? -before[i] : before[i], after[i], "Reversed placement component " + i);
                Check(document.TrySetTrials(Trial(300), out error), error ?? "Trial failed.");
                Number(150, document.GetPortPreview("Control")[0], "Reversed placement still follows parameter");
                var twice = document.PreparePortAxisReversal(reversed.Text, "Control", out error);
                Check(twice != null && twice.Text == placed && File.ReadAllText(fixture.Template.ParametersPath) == json,
                    error ?? "Second reversal did not restore the source or changed JSON.");
                Check(!document.CanReversePortAxis(placed, "Control"), "Reversal accepted a stale source.");

                string invalid = placed.Replace("Vector3D(-2, 1, 0)", "Vector3D(1, 2, 0)");
                document.Refresh(invalid, fixture.Parser.Analyze(invalid));
                Check(!document.CanReversePortAxis(invalid, "Control")
                    && document.PreparePortAxisReversal(invalid, "Control", out _) == null,
                    "Parallel axes allowed reversal.");
            }
        }
    }
}
