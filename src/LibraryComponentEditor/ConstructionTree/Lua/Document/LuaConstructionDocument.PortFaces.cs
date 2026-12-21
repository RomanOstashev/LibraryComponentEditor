using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        private const string FaceLinkPrefix = "-- LCE: PortFace=";
        private const string UnsupportedFace = "Выберите плоскую грань параллелепипеда или торец цилиндра с распознанными преобразованиями.";

        internal Change PreparePortFace(string source, string portName, Guid bodyId, int face, out string error)
        {
            error = UnsupportedFace;
            if (!IsCurrent(source) || Math.Abs((long)face) < 1 || Math.Abs((long)face) > 3
                || !Model.ResultSolids.Any(node => node.Id == bodyId))
                return null;
            var body = _snapshot.EntryFor(bodyId);
            if (_snapshot.FindConstruction(body.Name) != bodyId
                || _snapshot.Analysis.Constructions.Count(candidate => candidate.Name == body.Name) != 1
                || !TryFindPortPlacement(source, portName, out var port, out error))
                return null;

            error = UnsupportedFace;
            var fields = BuildFaceFields(source, bodyId, face, port?.Start ?? source.Length);
            if (fields == null)
                return null;
            var placement = PreparePortPlacement(source, portName, fields, out error);
            if (placement == null)
                return null;
            var entry = placement.Snapshot.Analysis.PortPlacements.Single(item => item.Name == portName);
            string text = placement.Text;
            var link = ReadFaceLink(text, entry.Start);
            string tag = FaceLinkPrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(body.Name)) + ":" + face;
            if (link.HasValue)
                text = text.Remove(link.Value.Start, link.Value.Length).Insert(link.Value.Start, tag);
            else
                text = LuaTextEdits.InsertLines(text, entry.Start, new[] { tag });
            var analysis = _parser.Analyze(text);
            error = analysis.Diagnostic;
            return error == null ? new Change(text, CreateSnapshot(analysis), portName) : null;
        }

        // Refresh stored expressions in the same history step when LCE changes the source solid.
        internal Change RefreshPortFaces(Change change, out string error)
        {
            error = null;
            var links = change.Snapshot.Analysis.PortPlacements.Select(port =>
                (port.Name, Link: ReadFaceLink(change.Text, port.Start))).Where(pair => pair.Link.HasValue).ToArray();
            if (links.Length == 0)
                return change;

            var document = new LuaConstructionDocument(_parser) { _parameters = _parameters };
            document.Accept(change);
            foreach (var pair in links)
            {
                var link = pair.Link.Value;
                var id = document.FindConstruction(link.Body);
                if (!id.HasValue)
                {
                    error = "Сначала удалите размещение порта, привязанного к этому телу.";
                    return null;
                }
                var refreshed = document.PreparePortFace(document._parsedText, pair.Name, id.Value, link.Face, out error);
                if (refreshed == null)
                {
                    error = error ?? UnsupportedFace;
                    return null;
                }
                document.Accept(refreshed);
            }
            return new Change(document._parsedText, document._snapshot, change.Name, change.PrimitiveValues);
        }

        internal Change DetachPortFace(Change change, out string error)
        {
            error = null;
            var port = change.Snapshot.Analysis.PortPlacements.FirstOrDefault(entry => entry.Name == change.Name);
            var link = port == null ? null : ReadFaceLink(change.Text, port.Start);
            if (!link.HasValue)
                return change;
            string text = change.Text.Remove(link.Value.Start, link.Value.Length);
            var analysis = _parser.Analyze(text);
            error = analysis.Diagnostic;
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

        private string[] BuildFaceFields(string source, Guid bodyId, int face, int offset)
        {
            int index = _snapshot.IndexOf(bodyId);
            var analysis = _snapshot.Analysis;
            var steps = new Stack<int>();
            var entry = analysis.Constructions[index];
            while (!LuaPrimitiveSignatures.HasEditablePlacement(entry.Operation))
            {
                if ((!LuaPrimitiveSignatures.IsTransform(entry.Operation) && entry.Operation != LuaPrimitiveSignatures.CloneOperation)
                    || entry.Inputs.Length == 0)
                    return null;
                steps.Push(index);
                index = entry.Inputs[0];
                entry = analysis.Constructions[index];
            }
            int axis = Math.Abs(face) - 1, sign = Math.Sign(face);
            int dimensions = LuaPrimitiveSignatures.Dimensions(entry.Operation).Count;
            if (dimensions == 2 && axis != 2)
                return null;

            string Raw(LuaNumber value)
            {
                if (value.Length <= 0 || value.Start + value.Length > offset)
                    return null;
                foreach (var leaf in value.Leaves.Where(leaf => leaf.Dependency >= 0))
                {
                    var dependency = analysis.Constructions[leaf.Dependency];
                    if (LuaParameterLocals.FindReference(analysis, leaf) == null && analysis.Constructions
                        .Skip(leaf.Dependency + 1).Any(candidate => candidate.Start < offset && candidate.Name == dependency.Name))
                        return null;
                }
                return DisplayFormula(source, value, true);
            }

            var sizes = entry.Numbers.Select(Raw).ToArray();
            if (sizes.Any(value => value == null))
                return null;
            var position = Enumerable.Range(0, 3).Select(i => sizes.Length > dimensions + i ? sizes[dimensions + i] : "0").ToArray();
            var z = new double[3];
            var x = new double[3];
            z[axis] = sign;
            x[axis == 0 ? 1 : 0] = 1;
            if (axis < 2)
                position[axis] = Add(position[axis], Scale(sizes[axis], sign * 0.5));
            position[2] = Add(position[2], Scale(sizes[dimensions - 1], axis == 2 ? (sign > 0 ? 1 : 0) : 0.5));

            foreach (int step in steps)
            {
                var transform = analysis.Constructions[step];
                if (transform.Operation == LuaPrimitiveSignatures.CloneOperation)
                    continue;
                var values = _snapshot.Values.GetTransform(step);
                var args = transform.Numbers.Select(Raw).ToArray();
                if (values == null || args.Any(value => value == null))
                    return null;
                if (transform.Operation == LuaPrimitiveSignatures.ShiftOperation)
                {
                    for (int i = 0; i < 3; i++)
                        position[i] = Add(position[i], args[i]);
                    continue;
                }

                // Translation and the pivot may use style parameters. Only fixed rotation angles and axes
                // can be folded into scalar coefficients; do not emit a misleading trial-size dependency.
                if (args.Skip(3).Any(arg => !NumberInput.TryReadReal(arg, out _)))
                    return null;
                double norm = Math.Sqrt(values.Skip(3).Take(3).Sum(v => v * v));
                if (!NumericValue.IsFinite(norm) || norm <= 0)
                    return null;
                var unit = values.Skip(3).Take(3).Select(v => v / norm).ToArray();
                double radians = values[6] % 360 * Math.PI / 180;
                double cosine = Math.Cos(radians), sine = Math.Sin(radians);
                var rotation = Enumerable.Range(0, 3).Select(row => Enumerable.Range(0, 3).Select(column =>
                    (row == column ? cosine : 0) + (1 - cosine) * unit[row] * unit[column] +
                    (row == column ? 0 : (column == (row + 2) % 3 ? 1 : -1) * sine * unit[3 - row - column]))
                    .ToArray()).ToArray();
                var relative = position.Select((value, i) => Add(value, Scale(args[i], -1))).ToArray();
                position = rotation.Select((row, i) => Add(args[i], row.Select((coefficient, j) =>
                    Scale(relative[j], coefficient)).Aggregate("0", Add))).ToArray();
                z = rotation.Select(row => row.Select((coefficient, i) => coefficient * z[i]).Sum()).ToArray();
                x = rotation.Select(row => row.Select((coefficient, i) => coefficient * x[i]).Sum()).ToArray();
                if (position.Any(value => value.Length > 3000))
                    return null;
            }
            return position.Concat(z.Concat(x).Select(value => LuaTextEdits.FormatNumber(Clean(value)))).ToArray();
        }

        private static double Clean(double value) => Math.Abs(value) < 1e-14 ? 0 : value;

        private static string Scale(string expression, double coefficient)
        {
            coefficient = Clean(coefficient);
            if (coefficient == 0) return "0";
            if (coefficient == 1) return expression;
            return NumberInput.TryReadReal(expression, out double value)
                ? LuaTextEdits.FormatNumber(Clean(value * coefficient))
                : $"({expression}) * {LuaTextEdits.FormatNumber(coefficient)}";
        }

        private static string Add(string left, string right)
        {
            if (left == "0") return right;
            if (right == "0") return left;
            return NumberInput.TryReadReal(left, out double a) && NumberInput.TryReadReal(right, out double b)
                ? LuaTextEdits.FormatNumber(Clean(a + b)) : $"({left}) + ({right})";
        }
    }
}
