using System;
using System.Linq;
using System.Text;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        private const string FaceLinkPrefix = "-- LCE: PortFace=";

        internal Change DetachPortFace(Change change, out string error)
        {
            error = null;
            var port = change.Snapshot.Analysis.PortPlacements.FirstOrDefault(entry => entry.Name == change.Name);
            var link = port == null ? null : ReadFaceLink(change.Text, port.Start);
            if (!link.HasValue)
                return change;
            string text = LuaTextEdits.RemoveStandaloneStatement(change.Text, link.Value.Start, link.Value.Length);
            var analysis = _parser.Analyze(text);
            error = analysis.ModelingDiagnostic;
            return error == null ? new Change(text, CreateSnapshot(analysis), change.Name) : null;
        }

        private static (int Start, int Length, string Body, int Face)? ReadFaceLink(string text, int statement)
        {
            int line = text.LastIndexOf('\n', Math.Max(0, statement - 1));
            if (line < 0 || !string.IsNullOrWhiteSpace(text.Substring(line + 1, statement - line - 1)))
                return null;
            int start = line > 0 ? text.LastIndexOf('\n', line - 1) + 1 : 0;
            string marker = text.Substring(start, line - start).TrimEnd('\r');
            if (!marker.StartsWith(FaceLinkPrefix, StringComparison.Ordinal))
                return null;
            var keys = marker.Substring(FaceLinkPrefix.Length).Split(':');
            if (keys.Length != 2 || !int.TryParse(keys[1], out int face))
                return null;
            try { return (start, marker.Length, Encoding.UTF8.GetString(Convert.FromBase64String(keys[0])), face); }
            catch (FormatException) { return null; }
        }

    }
}
