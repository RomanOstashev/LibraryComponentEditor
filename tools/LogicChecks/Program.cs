using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static int Main()
        {
            var checks = new (string Name, Action Run)[]
            {
                ("formulas and rejected trials", FormulasAndRejectedTrials),
                ("Lua integer formula precision", LuaIntegerFormulaPrecision),
                ("declaration and evaluation order", DeclarationAndEvaluationOrder),
                ("Lua and JSON save/reopen", SaveAndReopen),
                ("object type in Lua header", ObjectTypeInLuaHeader),
                ("object type preserves script encoding", ObjectTypeHeaderPreservesEncoding),
                ("static STDL presentation calls", StaticPresentationCalls),
                ("geometry publication warnings", GeometryPublicationWarnings),
                ("port placement, trials and safe updates", PortPlacementRoundTrip),
                ("port axis reversal and formula round-trip", ReversePortAxisRoundTrip),
                ("copy, shift and rotate", CopyShiftRotate),
                ("branch with multiple consumers", MultipleConsumers),
                ("fixed-point scale, identity and Lua round-trip", ScaleRoundTrip),
                ("ordered subtraction, publication and shared operands", SubtractionRoundTrip),
                ("parametric outdoor unit C09", OutdoorUnitRoundTrip),
                ("group Boolean union and round-trip", UnionRoundTrip),
                ("Boolean intersection and round-trip", IntersectionRoundTrip),
                ("sphere center, formulas and round-trip", SphereRoundTrip),
                ("cone radius, height, placement and rotation", ConeRoundTrip),
                ("elliptical cylinder and base conversion", EllipticalCylinderRoundTrip),
                ("pyramid dimensions, placement, formulas and rotation", PyramidRoundTrip),
                ("prism polygon, vertex editing and round-trip", PrismRoundTrip),
                ("local placement basis and reused primitive placement", PlacementRoundTrip),
                ("local placement actions and independent copy", PlacementActionsRoundTrip),
                ("named frame transform and lexical binding", NamedTransformRoundTrip),
                ("atomic multi-construction and port deletion", BatchRemoval),
                ("STDL tangent edge flag and saved source", TangentEdgesRoundTrip),
                ("inline Boolean method chains and safe editing", BooleanInlineChains),
                ("global constructors and publication shadowing", GlobalConstructorsAndPublications),
                ("JSON commit rechecks external edit", JsonCommitRechecksStagedVersion),
                ("paired sources at publication boundary", PairedSourcesAtCommit),
                ("trial revalidation after source changes", TrialsRevalidateOnModelChange),
                ("ambiguous imported parameter groups", AmbiguousParameterGroups),
                ("exact integer trial ranges and input", ExactIntegerTrials),
                ("unresolved Lua parameter references", UnresolvedParameterReferences),
                ("template history storage", HistoryStorage)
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
    }
}
