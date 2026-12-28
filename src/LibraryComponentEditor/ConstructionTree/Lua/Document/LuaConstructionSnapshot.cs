using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    // One index ties the parser's source positions to the IDs used by the tree and the scene.
    internal sealed class LuaConstructionSnapshot
    {
        private static readonly string[] PlacementArgumentNames = { "point.x", "point.y", "point.z", "z.x", "z.y", "z.z", "x.x", "x.y", "x.z" };

        private readonly Dictionary<Guid, int> _indexes = new Dictionary<Guid, int>();
        private readonly Dictionary<string, (string Operation, Guid Id)> _editable =
            new Dictionary<string, (string, Guid)>(StringComparer.Ordinal);

        internal LuaConstructionSnapshot(LuaAnalysis analysis, LuaConstructionSnapshot previous = null,
            StyleParameterValues parameters = null)
        {
            Analysis = analysis;
            Values = new LuaConstructionValues(analysis, parameters);
            ValueDiagnostic = Values.Diagnostic ?? Enumerable.Range(0, analysis.Constructions.Length)
                .Select(Values.CheckPrimitive).FirstOrDefault(message => message != null);
            var entries = analysis.Constructions;
            var repeatedNames = new HashSet<string>(entries.GroupBy(entry => entry.Name)
                .Where(group => group.Count() > 1).Select(group => group.Key), StringComparer.Ordinal);
            var ids = new Guid[entries.Length];
            var nodes = new ConstructionNode[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                bool editable = !entry.IsFragment && !repeatedNames.Contains(entry.Name);
                Guid id = (editable ? previous?.FindEditable(entry) : null) ?? Guid.NewGuid();
                if (editable)
                    _editable.Add(entry.Name, (entry.Operation, id));

                ids[i] = id;
                _indexes.Add(id, i);
                var inputs = entry.Inputs.Select(index => new ConstructionInput(ids[index], entry.ConsumesInputs && entries[index].Output == ConstructionOutput.Solid)).ToArray();
                nodes[i] = new ConstructionNode(id, entry.Name, entry.Operation, entry.Output,
                    new LuaSourceRange(entry.Start, entry.Length), DeclaredParameter(analysis, entry),
                    GetArguments(analysis, entry, ids).ToArray(), inputs,
                    LuaPrimitiveSignatures.HasEditablePlacement(entry.Operation) && entry.PlacementOffset < 0, entry.SolidName);
            }

            Model = analysis.PublishedSolids == null
                ? new ConstructionModel(nodes)
                : ConstructionModel.FromPublishedSolids(nodes, analysis.PublishedSolids.Select(index => ids[index]));
        }

        private static string DeclaredParameter(LuaAnalysis analysis, LuaConstruction entry)
        {
            if (!entry.IsParameterLocal)
                return null;
            return ParameterPath(LuaParameterLocals.FindReference(analysis, entry.Numbers[0]));
        }

        private static IEnumerable<ConstructionArgument> GetArguments(LuaAnalysis analysis, LuaConstruction entry, Guid[] ids)
        {
            var dimensions = LuaPrimitiveSignatures.Dimensions(entry.Operation, entry.DimensionCount);
            for (int i = 0; i < entry.Numbers.Length; i++)
            {
                var value = entry.Numbers[i];
                if (entry.Operation == LuaPrimitiveSignatures.TangentEdgesOperation)
                {
                    yield return new ConstructionArgument(value.Value == 1 ? "Показывать" : "Скрывать", null, null, false);
                    continue;
                }
                bool inPlacement = dimensions.Count > 0 && i >= dimensions.Count;
                bool shift = entry.Operation == LuaPrimitiveSignatures.ShiftOperation;
                bool scale = entry.Operation == LuaPrimitiveSignatures.ScaleOperation;
                string name = entry.Operation == LuaPrimitiveSignatures.PlacementOperation
                    ? PlacementArgumentNames[i]
                    : inPlacement ? LuaPrimitiveSignatures.PlacementPoint[i - dimensions.Count]
                    : dimensions.Count > 0 ? dimensions[i] : shift ? LuaPrimitiveSignatures.ShiftArguments[i]
                    : scale ? LuaPrimitiveSignatures.ScaleArguments[i]
                    : LuaPrimitiveSignatures.IsAngle(entry.Operation, i) || value.ToRadians ? "angle" : "Значение";
                var seen = new HashSet<(Guid? Input, string Path)>();
                foreach (var leaf in value.Leaves)
                {
                    Guid? input = leaf.Dependency < 0 ? (Guid?)null : ids[leaf.Dependency];
                    string path = ParameterPath(LuaParameterLocals.FindReference(analysis, leaf, includeConverted: true));
                    if (input == null && (path == null || dimensions.Count == 0 && entry.Operation != LuaPrimitiveSignatures.PlacementOperation && !shift && !scale && !LuaPrimitiveSignatures.IsAngle(entry.Operation, i) && !value.ToRadians && !value.IsFormula))
                        continue;
                    if (seen.Add((input, path)))
                        yield return new ConstructionArgument(name, input, path, inPlacement);
                }
            }
        }

        private static string ParameterPath(LuaParameterReference reference) => reference == null
            ? null : reference.Group.Name + "." + reference.Parameter.Name;

        internal LuaAnalysis Analysis { get; }
        internal LuaConstructionValues Values { get; }
        internal string ValueDiagnostic { get; }
        internal ConstructionModel Model { get; }
        internal int IndexOf(Guid id) => _indexes[id];
        internal bool TryGetIndex(Guid id, out int index) => _indexes.TryGetValue(id, out index);
        internal LuaConstruction EntryFor(Guid id) => Analysis.Constructions[IndexOf(id)];

        internal LuaConstruction EditableEntryFor(Guid id)
        {
            if (!_indexes.TryGetValue(id, out int index))
                return null;
            var entry = Analysis.Constructions[index];
            return FindEditable(entry) == id ? entry : null;
        }

        internal Guid? FindConstruction(string name) =>
            Model.Nodes.FirstOrDefault(node => node.Name == name)?.Id;

        private Guid? FindEditable(LuaConstruction entry) =>
            _editable.TryGetValue(entry.Name, out var match) &&
                LuaPrimitiveSignatures.SameConstructionKind(match.Operation, entry.Operation)
                ? match.Id : (Guid?)null;
    }
}
