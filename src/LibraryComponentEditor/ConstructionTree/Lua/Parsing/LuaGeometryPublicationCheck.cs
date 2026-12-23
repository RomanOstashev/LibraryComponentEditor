using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static class LuaGeometryPublicationCheck
    {
        internal static string Warning(LuaAnalysis analysis)
        {
            if (analysis.Diagnostic != null)
                return "Не удалось выполнить дополнительную проверку геометрии: " + analysis.Diagnostic;
            if (analysis.VisualizationDiagnostic != null)
                return "Ограничение дополнительного визуального анализа LCE (не ошибка RstBuilder): " +
                    analysis.VisualizationDiagnostic;

            // Publication is available only for scripts in the statically understood subset.
            // Unknown effects may publish geometry through aliases, functions or dynamic control flow.
            if (analysis.Publication == null || !analysis.Constructions.Any(node => node.Output == ConstructionOutput.Solid))
                return null;

            if (analysis.PublishedSolids == null)
                return "В Lua созданы тела, но нет вызова Style.SetDetailedGeometry(...). "
                    + "Детальная геометрия может отсутствовать после импорта в Renga.";
            if (analysis.PublishedSolids.Length == 0)
                return "В Lua созданы тела, но Style.SetDetailedGeometry(...) передаёт пустую детальную геометрию. "
                    + "Проверьте вызовы AddSolid перед публикацией.";
            return null;
        }
    }
}
