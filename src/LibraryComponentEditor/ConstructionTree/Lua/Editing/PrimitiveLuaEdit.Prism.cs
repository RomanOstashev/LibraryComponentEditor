using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static partial class PrimitiveLuaEdit
    {
        private static string PrismTable(int dimensions, Func<int, string> argument) =>
            "{ " + string.Join(", ", Enumerable.Range(0, (dimensions - 1) / 2)
                .Select(i => $"Point2D({argument(1 + 2 * i)}, {argument(2 + 2 * i)})")) + " }";

        internal static string EditPrismVertices(string text, LuaConstruction entry, int dimensions,
            double[] previous, double[] values, string[] references, int[] map, bool forcePlacement, bool[] literalOverrides = null)
        {
            int oldDimensions = entry.DimensionCount;
            int oldCount = (oldDimensions - 1) / 2;
            if (entry.Operation != LuaPrimitiveSignatures.PrismOperation
                || map.Length != (dimensions - 1) / 2
                || map.Any(index => index < -1 || index >= oldCount)
                || map.Where(index => index >= 0).Distinct().Count() != map.Count(index => index >= 0)
                || entry.PrismTableOffset < 0 || entry.PrismTableLength <= 0)
                return null;

            // Rebuilding a list is only safe if we never discard comments.
            // Retained points keep their literal/formula source verbatim when unchanged.
            string oldTable = text.Substring(entry.PrismTableOffset, entry.PrismTableLength);
            if (oldTable.Contains("--"))
                return null;
            bool failed = false;
            string table = PrismTable(dimensions, i =>
            {
                int oldVertex = map[(i - 1) / 2];
                if (oldVertex < 0)
                    return Argument(values[i], references[i]);
                int oldIndex = 1 + 2 * oldVertex + (i - 1) % 2;
                var number = entry.Numbers[oldIndex];
                bool replaceLiteral = literalOverrides?[i] == true;
                if (references[i] == null && !replaceLiteral && previous[oldIndex] == values[i])
                    return text.Substring(number.Start, number.Length);
                if (references[i] == null && !replaceLiteral && !number.CanEditLiteral || number.Length == 0)
                    failed = true;
                return Argument(values[i], references[i]);
            });
            if (failed)
                return null;

            var edits = new List<(int Start, int Length, string Text)> {
                (entry.PrismTableOffset, entry.PrismTableLength, table)
            };
            if (!EditNumber(0, 0))
                return null;
            if (entry.PlacementOffset >= 0)
            {
                string placement = Placement(entry.Operation, dimensions, values, references, forcePlacement);
                if (placement.Length != 0)
                    edits.Add((entry.PlacementOffset, 0, placement));
            }
            else
                for (int i = 0; i < 3; i++)
                    if (!EditNumber(oldDimensions + i, dimensions + i))
                        return null;

            return LuaTextEdits.Apply(text, edits);

            bool EditNumber(int oldIndex, int index)
            {
                var number = entry.Numbers[oldIndex];
                bool replaceLiteral = literalOverrides?[index] == true;
                if (references[index] == null && !replaceLiteral && previous[oldIndex] == values[index])
                    return true;
                if (references[index] == null && !replaceLiteral && !number.CanEditLiteral || number.Length == 0)
                    return false;
                edits.Add((number.Start, number.Length, Argument(values[index], references[index])));
                return true;
            }
        }
    }
}
