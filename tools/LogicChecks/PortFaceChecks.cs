using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void FollowRotatedPortFace()
        {
            using (var fixture = new Fixture("ports.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                string cylinder = original.Replace("CreateBlock(bodyWidth, 300, 500)", "CreateRightCircularCylinder(30, bodyWidth)")
                    .Replace("geometry:AddSolid(body)", "local tilted = body:Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 1, 0)), math.rad(90))\ngeometry:AddSolid(tilted)");
                document = fixture.SaveScriptAndReopen(original, cylinder);
                var binding = document.PreparePortFace(cylinder, "Control", Id(document, "tilted"), 3, out var error);
                Check(binding != null, error ?? "Could not bind the rotated cap.");
                Check(binding.Text.Contains("PortFace=") && binding.Text.Contains("bodyWidth"), "The face dependency was not saved.");
                document = fixture.SaveScriptAndReopen(cylinder, binding.Text);
                var cap = document.GetPortPreview("Control");
                Number(200, cap[0], "Rotated cap X");
                Number(1, cap[3], "Rotated cap normal");
                Check(document.TrySetTrials(Trial(300), out error), error ?? "Could not test cap dimensions.");
                Number(300, document.GetPortPreview("Control")[0], "Trial rotated cap X");
                Check(document.PreparePortFace(binding.Text, "Control", Id(document, "tilted"), 1, out _) == null,
                    "The cylindrical wall was accepted as a planar face.");
                // A modeling edit to a literal is regenerated in the same commit, rather than leaving stale numbers.
                string changed = binding.Text.Replace("math.rad(90)", "math.rad(180)");
                var snapshot = new LuaConstructionSnapshot(fixture.Parser.Analyze(changed), parameters: document.ParameterValues);
                var revised = document.RefreshPortFaces(new LuaConstructionDocument.Change(changed, snapshot, "tilted"), out error);
                Check(revised != null, error ?? "The saved face could not follow a changed transform.");
                document = fixture.SaveScriptAndReopen(binding.Text, revised.Text);
                Number(-200, document.GetPortPreview("Control")[2], "Updated rotated cap Z");
            }
        }
    }
}
