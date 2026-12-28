using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal static class ConstructionLuaRemoval
    {
        internal static string Apply(string text, LuaConstruction node, int index, int[] releasedInputs,
            LuaAnalysis analysis)
        {
            string newline = LuaTextEdits.NewlineFor(text);
            if (node.InlineOrdinal > 0)
                return LuaTextEdits.Apply(text, new[] { (node.Start, node.Length,
                    string.Concat(node.Comments.Select(comment => " " + comment + newline))) });
            if (node.IsStandaloneMutation)
                return LuaTextEdits.Apply(text, new[] {
                    ReplaceStatement(text, node.Start, node.Length, node.Comments, Array.Empty<string>(), newline) });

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
                    LuaTextEdits.AddSolid(first.GeometryName, analysis.Constructions[input].SolidName)).ToArray();
                foreach (var add in group)
                    edits.Add(ReplaceStatement(text, add.Start, add.Length, add.Comments,
                        add == first ? commands : Array.Empty<string>(), newline));
            }

            return LuaTextEdits.Apply(text, edits);
        }

        internal static (int Start, int Length, string Text) ReplaceStatement(string text, int start, int length,
            string[] comments, string[] commands, string newline)
        {
            int end = start + length;
            int margin = start;
            while (margin > 0 && LuaTextEdits.IsHorizontalSpace(text[margin - 1]))
                margin--;
            bool startsLine = margin == 0 || text[margin - 1] == '\r' || text[margin - 1] == '\n';
            if (comments.Length == 0 && commands.Length == 0 && startsLine)
            {
                int lineEnd = end;
                while (lineEnd < text.Length && LuaTextEdits.IsHorizontalSpace(text[lineEnd]))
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
    }
}
