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

        internal static string GetIndexedName(HashSet<string> occupied, string prefix, int start)
        {
            for (int i = start; ; i++)
            {
                string name = prefix + i.ToString(CultureInfo.InvariantCulture);
                if (occupied.Add(name))
                    return name;
            }
        }

        internal static string InsertLines(string text, int offset, IEnumerable<string> lines)
        {
            if (offset < text.Length)
            {
                // Leave leading indentation on the original statement.
                while (offset > 0 && IsHorizontalSpace(text[offset - 1]))
                    offset--;
            }
            string newline = NewlineFor(text);
            string separator = offset > 0 && text[offset - 1] != '\n' && text[offset - 1] != '\r' ? newline : "";
            return text.Insert(offset, separator + string.Join(newline, lines) + newline);
        }

        internal static string RemoveStandaloneStatement(string text, int start, int length)
        {
            int lineStart = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
            int end = start + length;
            int newline = text.IndexOf('\n', end);
            int lineEnd = newline < 0 ? text.Length : newline;
            if (!string.IsNullOrWhiteSpace(text.Substring(lineStart, start - lineStart))
                || !string.IsNullOrWhiteSpace(text.Substring(end, lineEnd - end)))
                return text.Remove(start, length);

            int removeEnd = newline < 0 ? text.Length : newline + 1;
            while (removeEnd < text.Length)
            {
                int next = text.IndexOf('\n', removeEnd);
                int tail = next < 0 ? text.Length : next;
                if (!string.IsNullOrWhiteSpace(text.Substring(removeEnd, tail - removeEnd)))
                    break;
                removeEnd = next < 0 ? text.Length : next + 1;
            }
            while (lineStart > 0)
            {
                int previousBreak = lineStart - 1;
                int previousStart = previousBreak == 0 ? 0 : text.LastIndexOf('\n', previousBreak - 1) + 1;
                if (!string.IsNullOrWhiteSpace(text.Substring(previousStart, previousBreak - previousStart)))
                    break;
                lineStart = previousStart;
            }
            return text.Remove(lineStart, removeEnd - lineStart);
        }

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
