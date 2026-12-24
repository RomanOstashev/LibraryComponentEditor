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
                    new[] { 0d, 0, 0, 1, 0, 0, 2, 0, 0 } })
                    Check(document.PrepareEdit(new ConstructionEditRequest(original, operation, null, invalid, bindings), out _) == null
                        && document.IsCurrent(original), "Zero or parallel basis accepted.");
                var created = document.PrepareEdit(new ConstructionEditRequest(original, operation, null, basis, bindings), out var error);
                Check(created != null, error ?? "Basis creation failed.");
                Check(created.Name == "placement_1" && created.Text.Contains("Placement3D(Point3D(10, 20, 30), Vector3D(1, 0, 0), Vector3D(0, 1, 0))") &&
                    !created.Text.Contains("AddSolid(placement_1)") && created.Text.Contains("local unrelated = 17"), "Basis published as body or lost neighbor.");
                document = fixture.SaveScriptAndReopen(original, created.Text);
                var id = Id(document, created.Name);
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
        }
    }
}
