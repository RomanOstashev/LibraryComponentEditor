using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static class LuaTextEdits
    {
        internal static string NewlineFor(string text) =>
            text.Contains("\r\n") ? "\r\n" : text.Contains("\n") ? "\n" : Environment.NewLine;

        internal static bool IsHorizontalSpace(char value) => value == ' ' || value == '\t';

        internal static string FormatNumber(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        internal static string Quote(string text)
        {
            var literal = new StringBuilder("\"");
            foreach (char character in text)
            {
                if (character < ' ' || character == 127)
                    literal.Append('\\').Append(((int)character).ToString("D3", CultureInfo.InvariantCulture));
                else
                {
                    if (character == '"' || character == '\\')
                        literal.Append('\\');
                    literal.Append(character);
                }
            }
            return literal.Append('"').ToString();
        }

        internal static string AddSolid(string geometry, string body) => $"{geometry}:AddSolid({body})";

        internal static string Apply(string text, IEnumerable<(int Start, int Length, string Text)> edits)
        {
            // Offsets always refer to the original source, so apply edits from right to left.
            var result = new StringBuilder(text);
            foreach (var edit in edits.OrderByDescending(edit => edit.Start))
                result.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Text);
            return result.ToString();
        }
    }
}
