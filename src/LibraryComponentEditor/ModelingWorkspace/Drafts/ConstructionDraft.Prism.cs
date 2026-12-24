using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed partial class ConstructionDraft
    {
        private int[] _prismVertexMap;
        private int _originalPrismVertexCount;
        internal bool IsPrism => Operation == LuaPrimitiveSignatures.PrismOperation;
        internal int PrismVertexCount => IsPrism ? (OriginIndex - 1) / 2 : 0;
        internal bool HasPrismTopologyChanges => IsPrism && !_prismVertexMap.SequenceEqual(Enumerable.Range(0, _originalPrismVertexCount));
        internal int[] PrismEditMap => TargetId.HasValue && HasPrismTopologyChanges ? _prismVertexMap : null;
        internal bool[] DeferredLiteralOverrides => UsesDeferredEdits ? Fields.Select(field => field.HasLiteralOverride).ToArray() : null;
        internal string ModelParameterSnapshot { get; private set; }
        internal void CaptureModelParameters(string snapshot) => ModelParameterSnapshot = snapshot;

        private void InitializePrismVertices()
        {
            if (!IsPrism)
                return;
            _originalPrismVertexCount = PrismVertexCount;
            _prismVertexMap = Enumerable.Range(0, PrismVertexCount).ToArray();
        }

        internal int PrismVertexIndex(DraftField selected)
        {
            if (!IsPrism)
                return -1;
            int index = Array.IndexOf(Fields.ToArray(), selected);
            return index >= 1 && index < OriginIndex ? (index - 1) / 2 : -1;
        }

        internal bool AddPrismVertex(int after, StyleParameterValues parameters)
        {
            int count = PrismVertexCount;
            if (!IsPrism || count >= LuaPrimitiveSignatures.MaxPrismVertices)
                return false;
            if (after < 0 || after >= count)
                after = count - 1;
            int next = (after + 1) % count;
            int offset = 1 + 2 * (after + 1);
            var fields = Fields.ToList();
            double Midpoint(int axis)
            {
                return fields[1 + 2 * after + axis].TryRead(parameters, out double a)
                    && fields[1 + 2 * next + axis].TryRead(parameters, out double b)
                    ? a / 2 + b / 2 : 0;
            }
            var newFields = Enumerable.Range(0, 2).Select(axis =>
                new DraftField("", Midpoint(axis), 0, false, false, true, null, null)).ToArray();
            fields.InsertRange(offset, newFields);
            var map = _prismVertexMap.ToList();
            map.Insert(after + 1, -1);
            SetPrismFields(fields, map);
            return true;
        }

        internal bool RemovePrismVertex(int index)
        {
            if (!IsPrism || PrismVertexCount <= 3 || index < 0 || index >= PrismVertexCount)
                return false;
            var fields = Fields.ToList();
            fields.RemoveRange(1 + 2 * index, 2);
            var map = _prismVertexMap.ToList();
            map.RemoveAt(index);
            SetPrismFields(fields, map);
            return true;
        }

        private void SetPrismFields(List<DraftField> fields, List<int> map)
        {
            var labels = ConstructionDraftFactory.PrimitiveFields(Operation, fields.Count - 3);
            Fields = Array.AsReadOnly(fields.Select((field, i) => field.Label == labels[i] ? field : field.WithLabel(labels[i])).ToArray());
            _prismVertexMap = map.ToArray();
        }
    }
}
