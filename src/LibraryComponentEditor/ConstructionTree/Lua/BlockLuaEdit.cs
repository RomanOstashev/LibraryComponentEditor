using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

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
            string newline = text.Contains("\r\n") ? "\r\n" : text.Contains("\n") ? "\n" : Environment.NewLine;
            string solid = $"local {name} = CreateBlock({Number(values[0])}, {Number(values[1])}, {Number(values[2])}{Placement(values)})";
            string geometry = publication.GeometryName;
            if (geometry != null)
            {
                string add = $"{geometry}:AddSolid({name})";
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
            lines.AddRange(results.Select(node => $"{geometry}:AddSolid({node.Name})"));
            lines.Add($"{geometry}:AddSolid({name})");
            lines.Add($"Style.SetDetailedGeometry({geometry})");
            return InsertLines(text, publication.Offset, newline, lines);
        }

        private static string InsertLines(string text, int offset, string newline, IEnumerable<string> lines)
        {
            if (offset < text.Length)
            {
                // Leave leading indentation on the original statement.
                while (offset > 0 && (text[offset - 1] == ' ' || text[offset - 1] == '\t'))
                    offset--;
            }
            string separator = offset > 0 && text[offset - 1] != '\n' && text[offset - 1] != '\r' ? newline : "";
            return text.Insert(offset, separator + string.Join(newline, lines) + newline);
        }

        internal static string Edit(string text, LuaConstruction entry, double[] values)
        {
            var edits = new List<(int Start, int Length, string Text)>();
            for (int i = 0; i < entry.Numbers.Length; i++)
            {
                var before = entry.Numbers[i];
                if (before.Value == values[i])
                    continue;
                if (before.Length == 0)
                    return null;
                edits.Add((before.Start, before.Length, Number(values[i])));
            }

            string placement = Placement(values);
            if (entry.PlacementOffset >= 0 && placement.Length > 0)
                edits.Add((entry.PlacementOffset, 0, placement));

            var next = new StringBuilder(text);
            foreach (var edit in edits.OrderByDescending(item => item.Start))
                next.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Text);
            return next.ToString();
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

        private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static string Placement(double[] values)
        {
            if (values[3] == 0 && values[4] == 0 && values[5] == 0)
                return "";
            return $", Placement3D(Point3D({Number(values[3])}, {Number(values[4])}, {Number(values[5])}), Vector3D(0, 0, 1), Vector3D(1, 0, 0))";
        }
    }
}
