using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static class ConstructionLuaRemoval
    {
        internal static string Apply(string text, LuaConstruction node, int index, int[] releasedInputs,
            LuaAnalysis analysis)
        {
            string newline = text.Contains("\r\n") ? "\r\n" : text.Contains("\n") ? "\n" : Environment.NewLine;
            var edits = new List<(int Start, int Length, string Text)>
            {
                ReplaceStatement(text, node.Start, node.Length, node.Comments, Array.Empty<string>(), newline)
            };
            foreach (var group in analysis.Additions.Where(add => add.Body == index).GroupBy(add => add.GeometryOffset))
            {
                var first = group.First();
                var publication = analysis.Publication;
                bool beforePublication = publication != null && publication.GeometryName == first.GeometryName
                    && first.Start < publication.Offset;
                var alreadyAdded = new HashSet<int>(analysis.Additions.Where(add => add.GeometryOffset == first.GeometryOffset
                    && (!beforePublication || add.Start < publication.Offset)).Select(add => add.Body));
                var toRestore = releasedInputs.Where(input => !alreadyAdded.Contains(input)).ToArray();
                if (toRestore.Except(first.VisibleInputs).Any())
                    return null;

                var commands = toRestore.Select(input =>
                    $"{first.GeometryName}:AddSolid({analysis.Constructions[input].Name})").ToArray();
                foreach (var add in group)
                    edits.Add(ReplaceStatement(text, add.Start, add.Length, add.Comments,
                        add == first ? commands : Array.Empty<string>(), newline));
            }

            var result = new StringBuilder(text);
            foreach (var edit in edits.OrderByDescending(edit => edit.Start))
                result.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Text);
            return result.ToString();
        }

        private static (int Start, int Length, string Text) ReplaceStatement(string text, int start, int length,
            string[] comments, string[] commands, string newline)
        {
            int end = start + length;
            int margin = start;
            while (margin > 0 && IsHorizontalSpace(text[margin - 1]))
                margin--;
            bool startsLine = margin == 0 || text[margin - 1] == '\r' || text[margin - 1] == '\n';
            if (comments.Length == 0 && commands.Length == 0 && startsLine)
            {
                int lineEnd = end;
                while (lineEnd < text.Length && IsHorizontalSpace(text[lineEnd]))
                    lineEnd++;
                if (lineEnd == text.Length || text[lineEnd] == '\r' || text[lineEnd] == '\n')
                {
                    if (lineEnd < text.Length && text[lineEnd] == '\r')
                        lineEnd++;
                    if (lineEnd < text.Length && text[lineEnd] == '\n')
                        lineEnd++;
                    return (margin, lineEnd - margin, "");
                }
            }

            string separator = newline + (startsLine ? text.Substring(margin, start - margin) : "");
            string replacement = string.Concat(comments.Select(comment => comment + separator))
                + string.Join(separator, commands);
            return (start, length, replacement);
        }

        private static bool IsHorizontalSpace(char value) => value == ' ' || value == '\t';
    }
}
