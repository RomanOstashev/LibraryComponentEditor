using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.LogicChecks
{
    internal static partial class Program
    {
        private static void GlobalConstructorsAndPublications()
        {
            using (var fixture = new Fixture("formulas.lua"))
            {
                const string publish = "\nlocal g = ModelGeometry()\ng:AddSolid(body)\nStyle.SetDetailedGeometry(g)";
                foreach (var (operation, args, replacement) in new[] {
                    (LuaPrimitiveSignatures.BlockOperation, "100, 100, 100", "function(...) return CreateSphere(7) end"),
                    (LuaPrimitiveSignatures.SphereOperation, "100", "function(...) return CreateBlock(7, 7, 7) end"),
                    (LuaPrimitiveSignatures.ConeOperation, "100, 100", "function(...) return CreateSphere(7) end")
                })
                {
                    string body = $"\nlocal body = {operation}({args})" + publish;
                    foreach (string shadow in new[] {
                        $"_G.{operation} = {replacement}",
                        $"_ENV['{operation}'] = {replacement}",
                        $"rawset(_G, '{operation}', {replacement})",
                        $"local function replace() _G.{operation} = {replacement} end\nreplace()"
                    })
                        Check(fixture.Parser.Analyze(shadow + body).VisualizationDiagnostic != null,
                            "A replaced global constructor was interpreted as built-in STDL: " + shadow);

                    foreach (string harmless in new[] {
                        $"do local _G = {{}}; _G.{operation} = {replacement} end",
                        $"local function unused() _G.{operation} = {replacement} end"
                    })
                    {
                        var document = fixture.Open();
                        string source = harmless + body;
                        document.Refresh(source, fixture.Parser.Analyze(source));
                        Check(document.IsCurrent(source) && Shape(document, "body").Operation == operation,
                            "An unrelated local or unexecuted write blocked STDL: " + harmless);
                    }
                }

                string geometry = "\nlocal body = CreateBlock(100, 100, 100)" + publish;
                foreach (string shadow in new[] {
                    "_G.ModelGeometry = function() return {AddSolid=function(self,x) end} end",
                    "_G.Style = {SetDetailedGeometry=function(g) end}",
                    "Style.SetDetailedGeometry = function(g) end",
                    "_G.Style.SetDetailedGeometry = function(g) end",
                    "function _G.Style.SetDetailedGeometry(g) end",
                    "rawset(Style, 'SetDetailedGeometry', function(g) end)"
                })
                    Check(fixture.Parser.Analyze(shadow + geometry).VisualizationDiagnostic != null,
                        "A replaced publication API produced a misleading preview: " + shadow);
                string safe = "local function unused() Style.SetDetailedGeometry = function(g) end end" + geometry;
                var safeDocument = fixture.Open();
                safeDocument.Refresh(safe, fixture.Parser.Analyze(safe));
                Check(safeDocument.IsCurrent(safe) && Shape(safeDocument, "body").Operation == LuaPrimitiveSignatures.BlockOperation,
                    "An unexecuted write to the publication API blocked a known STDL publication.");
            }
        }
    }
}
