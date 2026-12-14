using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static class BlockLuaEdit
    {
        internal static string Create(string text, LuaPublication publication, IReadOnlyList<ConstructionNode> results,
            int ordinal, double[] values, out string name)
        {
            name = null;
            if (publication == null)
                return null;

            var occupied = new HashSet<string>(publication.Identifiers, StringComparer.Ordinal);
            name = GetIndexedName(occupied, "block_", ordinal);
            string newline = LuaTextEdits.NewlineFor(text);
            string dimensions = string.Join(", ", values.Take(3).Select(LuaTextEdits.FormatNumber));
            string solid = $"local {name} = CreateBlock({dimensions}{Placement(values)})";
            string geometry = publication.GeometryName;
            if (geometry != null)
            {
                string add = LuaTextEdits.AddSolid(geometry, name);
                if (publication.SolidOffset == publication.Offset)
                    return InsertLines(text, publication.Offset, newline, new[] { solid, add });

                // Apply the later insertion first so the declaration offset still refers to the original text.
                var withSolid = InsertLines(text, publication.Offset, newline, new[] { add });
                return InsertLines(withSolid, publication.SolidOffset, newline, new[] { solid });
            }

            var available = new HashSet<string>(publication.AvailableSolids, StringComparer.Ordinal);
            if (results.Any(node => !available.Remove(node.Name)))
                return null;
            geometry = occupied.Add("detailedGeometry") ? "detailedGeometry" : GetIndexedName(occupied, "detailedGeometry", 2);
            var lines = new List<string> { solid, $"local {geometry} = ModelGeometry()" };
            lines.AddRange(results.Select(node => LuaTextEdits.AddSolid(geometry, node.Name)));
            lines.Add(LuaTextEdits.AddSolid(geometry, name));
            lines.Add($"Style.SetDetailedGeometry({geometry})");
            return InsertLines(text, publication.Offset, newline, lines);
        }

        private static string InsertLines(string text, int offset, string newline, IEnumerable<string> lines)
        {
            if (offset < text.Length)
            {
                // Leave leading indentation on the original statement.
                while (offset > 0 && LuaTextEdits.IsHorizontalSpace(text[offset - 1]))
                    offset--;
            }
            string separator = offset > 0 && text[offset - 1] != '\n' && text[offset - 1] != '\r' ? newline : "";
            return text.Insert(offset, separator + string.Join(newline, lines) + newline);
        }

        internal static string Edit(string text, LuaConstruction entry, double[] previous, double[] values)
        {
            var edits = new List<(int Start, int Length, string Text)>();
            for (int i = 0; i < entry.Numbers.Length; i++)
            {
                var before = entry.Numbers[i];
                if (previous[i] == values[i])
                    continue;
                if (before.Length == 0)
                    return null;
                edits.Add((before.Start, before.Length, LuaTextEdits.FormatNumber(values[i])));
            }

            string placement = Placement(values);
            if (entry.PlacementOffset >= 0 && placement.Length > 0)
                edits.Add((entry.PlacementOffset, 0, placement));

            return LuaTextEdits.Apply(text, edits);
        }

        private static string GetIndexedName(HashSet<string> occupied, string prefix, int start)
        {
            for (int i = start; ; i++)
            {
                string name = prefix + i.ToString(CultureInfo.InvariantCulture);
                if (occupied.Add(name))
                    return name;
            }
        }

        private static string Placement(double[] values)
        {
            if (values[3] == 0 && values[4] == 0 && values[5] == 0)
                return "";
            string origin = string.Join(", ", values.Skip(3).Take(3).Select(LuaTextEdits.FormatNumber));
            return $", Placement3D(Point3D({origin}), Vector3D(0, 0, 1), Vector3D(1, 0, 0))";
        }
    }
}
