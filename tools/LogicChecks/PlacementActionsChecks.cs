using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void PlacementActionsRoundTrip()
        {
            var frame = PlacementBasis.Identity;
            var regular = PlacementBasis.Transform(frame, LuaPrimitiveSignatures.RotateOperation,
                new[] { 0d, 0, 0, 0, 0, 1, 30 });
            var wrapped = PlacementBasis.Transform(frame, LuaPrimitiveSignatures.RotateOperation,
                new[] { 0d, 0, 0, 0, 0, 1, 360000000000030d });
            Check(regular.SequenceEqual(wrapped), "Basis rotation did not reduce large angles like solid rotation.");

            using (var fixture = new Fixture("transforms.lua"))
            {
                fixture.Open();
                string source = "local basis = Placement3D(Point3D(10,0,0), Vector3D(0,0,1), Vector3D(1,0,0))\n"+
                    "local body = CreateRightCircularCylinder(20,120,basis)\nlocal result = ModelGeometry()\nresult:AddSolid(body)\nStyle.SetDetailedGeometry(result)";
                var document = fixture.SaveScriptAndReopen(fixture.Template.Script, source);
                var shift = document.PrepareEdit(new ConstructionEditRequest(source, LuaPrimitiveSignatures.ShiftOperation, null,
                    new[] {20d, 0, 0}, new StyleParameterOption[3], inputId: Id(document, "basis")), out var error);
                Check(shift != null && shift.Text.Contains(":Shift(20, 0, 0)"), error ?? "Basis shift did not generate STDL method.");
                document = fixture.SaveScriptAndReopen(source, shift.Text);
                Number(30, Shape(document, "body").Placement[0], "Body follows shifted basis");
                var shiftId = Id(document, shift.Name);
                Check(document.Model.GetNode(shiftId).Output == ConstructionOutput.Auxiliary, "Basis action became a solid.");
                Check(document.Model.SceneRoot(shiftId) == Id(document, "basis") &&
                    document.Model.BasisTerminal(Id(document, "basis")) == shiftId,
                    "Basis constructor and transformation do not share canonical identity.");
                Check(!document.CanDerive(shift.Text, Id(document, "basis"), LuaPrimitiveSignatures.ShiftOperation), "Intermediate basis selected as terminal.");
                var preview = document.GetBasisActionPreview(new ConstructionEditRequest(shift.Text,
                    LuaPrimitiveSignatures.PlacementOperation, Id(document, "basis"),
                    new[] { 70d, 0, 0, 0, 0, 1, 1, 0, 0 }, new StyleParameterOption[9]), out _, out error);
                Check(preview != null && preview[0] == 90 && document.IsCurrent(shift.Text),
                    error ?? "Editing base origin did not preview its terminal frame.");
                var copy = document.PrepareEdit(new ConstructionEditRequest(shift.Text, LuaPrimitiveSignatures.CloneOperation, null,
                    Array.Empty<double>(), Array.Empty<StyleParameterOption>(), inputId: shiftId), out error);
                Check(copy != null && copy.Text.Contains("= basis:Clone()") && !copy.Text.Contains("AddSolid(placement_"), error ?? "Basis copy not independent auxiliary.");
                document = fixture.SaveScriptAndReopen(shift.Text, copy.Text);
                var rotation = document.PrepareEdit(new ConstructionEditRequest(copy.Text, LuaPrimitiveSignatures.RotateOperation, null,
                    new[] {0d,0,0,0,1,0,90}, new StyleParameterOption[7], inputId: Id(document, copy.Name)), out error);
                Check(rotation != null && rotation.Text.Contains(":Rotate(Axis3D("), error ?? "Basis rotation did not generate STDL method.");
                document = fixture.SaveScriptAndReopen(copy.Text, rotation.Text);
                Number(30, Shape(document, "body").Placement[0], "Independent original origin");
                var basisId = Id(document, "basis");
                var copyId = Id(document, copy.Name);
                var rotationId = Id(document, rotation.Name);
                Check(document.Model.BasisTerminals.SequenceEqual(new[] { (basisId, Id(document, shift.Name)), (copyId, rotationId) }) &&
                    document.Model.SceneRoot(rotationId) == copyId && document.Model.BasisTerminal(basisId) == Id(document, shift.Name),
                    "Basis terminal index lost declaration order or merged an independent clone.");
                var rotated = document.GetBasis(rotationId);
                Check(rotated[0] == 0 && rotated[2] == -30 && rotated[3] == 1 && rotated[5] == 0, "Clone did not rotate correctly.");
                Check(document.Model.ResultSolids.Count == 1, "Basis action polluted geometry publication.");
                Check(document.PlacementChoices(rotation.Text, null).Any(choice => choice.Name == copy.Name && choice.Id == Id(document, rotation.Name)), "Rotated basis not offered by actual Lua variable.");
                // Many consecutive actions share the same evaluated prefix;
                // querying an intermediate frame must not change later results.
                string chain = source.Replace("Vector3D(1,0,0))",
                    "Vector3D(1,0,0))" + string.Concat(Enumerable.Repeat(":Shift(1,0,0)", 64)));
                document = fixture.SaveScriptAndReopen(rotation.Text, chain);
                Number(74, Shape(document, "body").Placement[0], "Long basis chain");
                var original = document.GetBasis(Id(document, "basis"));
                Number(10, original[0], "Original frame preserved");
                original[0] = -100;
                Number(10, document.GetBasis(Id(document, "basis"))[0], "Cached frame not exposed for mutation");
                Number(74, Shape(document, "body").Placement[0], "Repeated basis chain preview");

                // A named basis must not be interpreted through constructors
                // which Lua has replaced, including the Axis3D used by Rotate.
                string rotatedSource = source.Replace("Vector3D(1,0,0))",
                    "Vector3D(1,0,0)):Rotate(Axis3D(Point3D(0,0,0), Vector3D(0,1,0)), math.rad(90))");
                string axisOverride = "_G.Axis3D = (function(original) return function(p,d) return original(p, Vector3D(1,0,0)) end end)(Axis3D)";
                foreach (string shadow in new[] {
                    axisOverride,
                    "rawset(_G, 'Axis3D', function(p,d) return nil end)",
                    "local Axis3D = function(p,d) return nil end",
                    "_G.Point3D = function(x,y,z) return nil end",
                    "_G.Vector3D = function(x,y,z) return nil end",
                    "local function replace() _G.Axis3D = function(p,d) return nil end end; replace()"
                })
                {
                    var rejected = fixture.Parser.Analyze(shadow + "\n" + rotatedSource);
                    Check(rejected.Diagnostic == null && rejected.VisualizationDiagnostic != null,
                        "A shadowed basis rotation constructor was treated as STDL: " + shadow);
                }
                var supported = fixture.Parser.Analyze(rotatedSource);
                Check(supported.Diagnostic == null && supported.VisualizationDiagnostic == null &&
                    supported.Constructions.Any(node => node.IsBasis && node.Operation == LuaPrimitiveSignatures.RotateOperation),
                    "The standard Axis3D rotation was not recognized.");
                var unrelated = fixture.Parser.Analyze("do local _G = {}; _G.Axis3D = function() end end\n" + rotatedSource);
                Check(unrelated.Diagnostic == null && unrelated.VisualizationDiagnostic == null,
                    "An unrelated local table disabled a valid STDL rotation.");

                // The action writer must also reject the generated candidate
                // when its insertion scope sees an overridden Axis3D.
                string protectedSource = axisOverride + "\n" + source;
                document = fixture.SaveScriptAndReopen(chain, protectedSource);
                var rejectedRotation = document.PrepareEdit(new ConstructionEditRequest(protectedSource,
                    LuaPrimitiveSignatures.RotateOperation, null, new[] {0d, 0, 0, 0, 1, 0, 90},
                    new StyleParameterOption[7], inputId: Id(document, "basis")), out error);
                Check(rejectedRotation == null && document.IsCurrent(protectedSource),
                    "Generated basis rotation accepted an overridden Axis3D.");

                // Previously valid auxiliary consumers must remain valid even
                // if no primitive uses them. 4e18 advances a 300 mm X axis;
                // 8e18 rounds its endpoint back to the origin.
                const string unboundCopy = "local basis = Placement3D(Point3D(0,0,0), Vector3D(0,0,1), Vector3D(1,0,0))\n" +
                    "local copy = basis:Clone():Shift(4e18,0,0)\nlocal body = CreateBlock(10,10,10)\n" +
                    "local result = ModelGeometry()\nresult:AddSolid(body)\nStyle.SetDetailedGeometry(result)";
                document = fixture.SaveScriptAndReopen(protectedSource, unboundCopy);
                var originalId = Id(document, "basis");
                var unboundCopyId = Id(document, "copy");
                Check(document.GetBasis(document.Model.BasisTerminal(unboundCopyId)) != null, "Precision fixture copy was already invalid.");
                var movedFrame = PlacementBasis.Identity;
                movedFrame[0] = 4e18;
                Check(document.PrepareEdit(new ConstructionEditRequest(unboundCopy, LuaPrimitiveSignatures.PlacementOperation,
                    originalId, movedFrame, new StyleParameterOption[9]), out error) == null && error?.Contains("copy") == true,
                    "Changing the original saved an invalid unbound coordinate-system copy.");
                Check(document.PrepareEdit(new ConstructionEditRequest(unboundCopy, LuaPrimitiveSignatures.ShiftOperation,
                    null, new[] {4e18, 0d, 0}, new StyleParameterOption[3], inputId: originalId), out error) == null &&
                    error?.Contains("copy") == true && document.IsCurrent(unboundCopy), "Shifting the original saved an invalid unbound copy.");

                string opaque = source.Replace("local body", "local alias = basis\nalias:Shift(20,0,0)\nlocal body");
                Check(fixture.Parser.Analyze(opaque).VisualizationDiagnostic != null, "Unknown mutable basis alias was previewed silently.");

                // A captured frame can be mutated through a call after the
                // geometry is published, even though its declaration is intact.
                foreach (string closure in new[] {
                    "local function move() basis:Shift(250,0,0) end; move()",
                    "local function move() local alias = basis; alias:Shift(250,0,0) end; local invoke = move; invoke()",
                    "local move = function() basis:Shift(250,0,0) end; move()",
                    "do end; local function move() basis:Shift(250,0,0) end; move()",
                    "(function() basis:Shift(250,0,0) end)()"
                })
                {
                    var mutation = fixture.Parser.Analyze(source + "\n;" + closure);
                    Check(mutation.Diagnostic == null && mutation.VisualizationDiagnostic != null,
                        "Opaque closure mutation of a captured basis was previewed silently: " + closure);
                }

                foreach (string harmless in new[] {
                    "local function move() basis:Shift(250,0,0) end",
                    "local move = function() basis:Shift(250,0,0) end",
                    "local function move() local basis = 'unrelated'; return basis end; move()",
                    "local function move(basis) return basis end; move(17)"
                })
                {
                    var unmodified = fixture.Parser.Analyze(source + "\n;" + harmless);
                    Check(unmodified.Diagnostic == null && unmodified.VisualizationDiagnostic == null,
                        "An uncalled closure or unrelated lexical variable disabled valid basis preview: " + harmless);
                }
            }
        }
    }
}
