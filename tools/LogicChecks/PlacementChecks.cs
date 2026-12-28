using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void PlacementRoundTrip()
        {
            const string operation = LuaPrimitiveSignatures.PlacementOperation;
            var basis = new[] { 10d, 20, 30, 1, 0, 0, 0, 1, 0 };
            Check(PlacementBasis.TryAxes(basis, out var x, out var y, out var z)
                && x.SequenceEqual(new[] { 0d, 1, 0 }) && y.SequenceEqual(new[] { 0d, 0, 1 })
                && z.SequenceEqual(new[] { 1d, 0, 0 }), "YZ basis orientation incorrect.");
            using (var fixture = new Fixture("transforms.lua"))
            {
                var document = fixture.Open();
                string original = fixture.Template.Script;
                var bindings = new StyleParameterOption[9];
                foreach (var invalid in new[] { new[] { 0d, 0, 0, 0, 0, 0, 1, 0, 0 },
                    new[] { 0d, 0, 0, 1, 0, 0, 2, 0, 0 },
                    new[] { 1e20, 1e20, 1e20, 0, 0, 1, 1, 0, 0 } })
                    Check(document.PrepareEdit(new ConstructionEditRequest(original, operation, null, invalid, bindings), out _) == null
                        && document.IsCurrent(original), "Zero or parallel basis accepted.");
                var created = document.PrepareEdit(new ConstructionEditRequest(original, operation, null, basis, bindings), out var error);
                Check(created != null, error ?? "Basis creation failed.");
                Check(created.Name == "placement_1" && created.Text.Contains("Placement3D(Point3D(10, 20, 30), Vector3D(1, 0, 0), Vector3D(0, 1, 0))") &&
                    !created.Text.Contains("AddSolid(placement_1)") && created.Text.Contains("local unrelated = 17"), "Basis published as body or lost neighbor.");
                document = fixture.SaveScriptAndReopen(original, created.Text);
                var id = Id(document, created.Name);
                Check(document.Model.ResultSolids.All(body => document.PlacementChoices(created.Text, body.Id).Any(choice => choice.Id == id)
                    || document.Model.GetNode(body.Id).Operation == LuaPrimitiveSignatures.CloneOperation
                    || LuaPrimitiveSignatures.IsTransform(document.Model.GetNode(body.Id).Operation)),
                    "New basis was not declared before existing bodies.");
                Check(document.GetEditablePrimitive(created.Text, id).Values.SequenceEqual(basis), "Basis lost on reopen.");
                Check(document.PlacementChoices(created.Text, null).Any(choice => choice.Id == id), "Placement is not reusable.");

                var cylinder = document.PrepareEdit(new ConstructionEditRequest(created.Text, LuaPrimitiveSignatures.CylinderOperation, null,
                    new[] { 20d, 120, 10, 20, 30 }, new StyleParameterOption[5], placementId: id, changePlacementBinding: true), out error);
                Check(cylinder != null, error ?? "Cylinder could not use named placement.");
                Check(cylinder.Text.Contains("CreateRightCircularCylinder(20, 120, placement_1)") && !cylinder.Text.Contains("AddSolid(placement_1)"),
                    "Named placement duplicated or published.");
                document = fixture.SaveScriptAndReopen(created.Text, cylinder.Text);
                var shape = Shape(document, cylinder.Name);
                Check(shape.Placement.SequenceEqual(basis) && shape.Values.SequenceEqual(new[] { 20d, 120, 10, 20, 30 }), "Named basis not retained in recipe.");
                var editable = document.GetEditablePrimitive(cylinder.Text, Id(document, cylinder.Name));
                Check(editable.PlacementId == Id(document, created.Name) && editable.ReadOnly.Skip(2).All(value => value), "Shared origin must not edit body-local coordinates.");

                var movedBasis = (double[])basis.Clone();
                movedBasis[0] = 50;
                var edited = document.PrepareEdit(new ConstructionEditRequest(cylinder.Text, operation,
                    Id(document, created.Name), movedBasis, bindings), out error);
                Check(edited != null, error ?? "Basis edit failed.");
                document = fixture.SaveScriptAndReopen(cylinder.Text, edited.Text);
                Number(50, Shape(document, cylinder.Name).Placement[0], "Dependent cylinder origin");
                Check(edited.Text.Contains("CreateRightCircularCylinder(20, 120, placement_1)"), "Basis edit rewrote dependent cylinder.");
                var copied = Derive(document, edited.Text, cylinder.Name, LuaPrimitiveSignatures.CloneOperation);
                document = fixture.SaveScriptAndReopen(edited.Text, copied.Text);
                Check(Shape(document, copied.Name).Placement.SequenceEqual(movedBasis), "Copy lost basis.");

                // Unbind explicitly without losing the source geometry publication.
                var local = new[] { 20d, 120, 50, 20, 30 };
                var detached = document.PrepareEdit(new ConstructionEditRequest(copied.Text, LuaPrimitiveSignatures.CylinderOperation,
                    Id(document, cylinder.Name), local, new StyleParameterOption[5], changePlacementBinding: true), out error);
                Check(detached != null && detached.Text.Contains("CreateRightCircularCylinder(20, 120, Placement3D("),
                    error ?? "Could not detach named placement.");
            }

            PlacementScopeChecks();
            PlacementPrecisionChecks();
        }

        private static void PlacementPrecisionChecks()
        {
            const string operation = LuaPrimitiveSignatures.BlockOperation;
            var basis = PlacementBasis.Identity;
            basis[0] = 1e18;
            Check(PlacementBasis.IsValid(basis), "Precision fixture must have representable axes.");
            Check(!PlacementBasis.PreservesPrimitive(operation, new[] { 10d, 10, 10, 1e18, 0, 0 }, basis) &&
                !PlacementBasis.PreservesPrimitive(LuaPrimitiveSignatures.CylinderOperation,
                    new[] { 10d, 10, 1e18, 0, 0 }, basis), "Visible frame accepted a collapsed body.");
            Check(PlacementBasis.PreservesPrimitive(operation, new[] { 512d, 10, 10, 1e18, 0, 0 }, basis),
                "Representable placed body was rejected.");
            var rotated = new[] { 1e18, 0, 0, 1, 0, 0, 0, 1, 0 };
            Check(!PlacementBasis.PreservesPrimitive(operation, new[] { 512d, 10, 10, 1e18, 0, 0 }, rotated) &&
                PlacementBasis.PreservesPrimitive(operation, new[] { 10d, 10, 512, 1e18, 0, 0 }, rotated),
                "Precision check must follow the actual local axes.");
            Check(PlacementBasis.PreservesPrimitive(LuaPrimitiveSignatures.PrismOperation,
                new[] { 512d, 0, 0, 10, 0, 0, 10, 1e18, 0, 0 }, rotated),
                "A rotated prism must not validate its local XY polygon as a world XY translation.");
            Check(PlacementBasis.PreservesPrimitive(operation, new[] { 1e-100, 1e-100, 1e-100, 0d, 0, 0 }, PlacementBasis.Identity),
                "An absolute volume tolerance rejected a representable tiny solid.");

            using (var fixture = new Fixture("transforms.lua"))
            {
                const string publish = "\nlocal result = ModelGeometry()\nresult:AddSolid(body)\nStyle.SetDetailedGeometry(result)";
                const string frame = "local basis = Placement3D(Point3D(0,0,0), Vector3D(0,0,1), Vector3D(1,0,0))\n";
                string source = frame + "local body = CreateBlock(10,10,10,basis)" + publish;
                fixture.Open();
                var document = fixture.SaveScriptAndReopen(fixture.Template.Script, source);
                var basisId = Id(document, "basis");
                var edit = document.PrepareEdit(new ConstructionEditRequest(source, LuaPrimitiveSignatures.PlacementOperation,
                    basisId, basis, new StyleParameterOption[9]), out var error);
                Check(edit == null && !string.IsNullOrEmpty(error) && document.IsCurrent(source) &&
                    Shape(document, "body").Placement[0] == 0, "Invalid dependent body was accepted by basis editor.");
                var shift = document.PrepareEdit(new ConstructionEditRequest(source, LuaPrimitiveSignatures.ShiftOperation,
                    null, new[] {1e18, 0d, 0}, new StyleParameterOption[3], inputId: basisId), out error);
                Check(shift == null && document.IsCurrent(source), "Moving a shared basis collapsed its dependent body.");

                string unbound = frame.Replace("Point3D(0,0,0)", "Point3D(1e18,0,0)") + "local body = CreateBlock(10,10,10)" + publish;
                document = fixture.SaveScriptAndReopen(source, unbound);
                foreach (Guid? target in new Guid?[] { null, Id(document, "body") })
                    Check(document.PrepareEdit(new ConstructionEditRequest(unbound, operation, target,
                        new[] { 10d, 10, 10, 1e18, 0, 0 }, new StyleParameterOption[6],
                        placementId: Id(document, "basis"), changePlacementBinding: true), out _) == null &&
                        document.IsCurrent(unbound), "Creation or binding accepted a collapsed placed body.");

                string invalidSource = unbound.Replace("CreateBlock(10,10,10)", "CreateBlock(10,10,10,basis)");
                document = fixture.SaveScriptAndReopen(unbound, invalidSource);
                Check(document.GetWorkingBody(Id(document, "body")) == null, "Manual Lua displayed a collapsed placed body.");

                string trial = "local width = Style.GetParameterValues()[\"Dimensions\"][\"Width\"]\n" +
                    frame.Replace("Point3D(0,0,0)", "Point3D((width-200)*5e15,0,0)") + "local body = CreateBlock(10,10,10,basis)" + publish;
                document = fixture.SaveScriptAndReopen(invalidSource, trial);
                Check(!document.TrySetTrials(new System.Collections.Generic.Dictionary<(string Group, string Name), double>
                    { [("Dimensions", "Width")] = 400d }, out error) && !document.TrialActive &&
                    Shape(document, "body").Placement[0] == 0, "A trial moved a valid body into a collapsed placement.");
            }
        }

        private static void PlacementScopeChecks()
        {
            using (var fixture = new Fixture("transforms.lua"))
            {
                const string first = "local p = Placement3D(Point3D(10,0,0), Vector3D(0,0,1), Vector3D(1,0,0))\n";
                const string publish = "\nlocal result = ModelGeometry()\nresult:AddSolid(body)\nStyle.SetDetailedGeometry(result)";
                var source = first + "local p = 'unrelated'\nlocal body = CreateRightCircularCylinder(20,120)" + publish;
                fixture.Open();
                var document = fixture.SaveScriptAndReopen(fixture.Template.Script, source);
                Check(!document.PlacementChoices(source, Id(document, "body")).Any() &&
                    !document.PlacementChoices(source, null).Any(), "Shadowed basis offered at unavailable insertion point.");

                string repeated = first + first.Replace("10,0,0", "60,0,0")
                    + "local body = CreateRightCircularCylinder(20,120,p)" + publish;
                document = fixture.SaveScriptAndReopen(source, repeated);
                var bodyId = Id(document, "body");
                var current = document.PlacementChoices(repeated, bodyId).Single();
                Check(current.Id == document.GetEditablePrimitive(repeated, bodyId).PlacementId && current.Values[0] == 60 &&
                    !document.PlacementChoices(repeated, null).Any(), "Current resolved basis was lost, or ambiguous basis offered for a new body.");
                var edit = document.PrepareEdit(new ConstructionEditRequest(repeated, LuaPrimitiveSignatures.CylinderOperation, bodyId,
                    new[] { 25d, 120, 60, 0, 0 }, new StyleParameterOption[5], placementId: current.Id), out var error);
                Check(edit != null && edit.Text.Contains("CreateRightCircularCylinder(25,120,p)"), error ?? "Could not edit body on existing resolved basis.");

                string parameterized = "local width = Style.GetParameterValues()[\"Dimensions\"][\"Width\"]\n" +
                    first.Replace("10,0,0", "width,0,0") + "local body = CreateRightCircularCylinder(20,120,p)" + publish;
                document = fixture.SaveScriptAndReopen(repeated, parameterized);
                Check(document.TrySetTrials(new System.Collections.Generic.Dictionary<(string Group, string Name), double>
                    { [("Dimensions", "Width")] = 300d }, out error), error ?? "Named basis trial failed.");
                Number(300, Shape(document, "body").Placement[0], "Trial basis origin");
                Check(document.TrySetTrials(null, out error), error ?? "Could not reset basis trial.");
                Number(200, Shape(document, "body").Placement[0], "Saved basis origin after trial");
            }
        }
    }
}
