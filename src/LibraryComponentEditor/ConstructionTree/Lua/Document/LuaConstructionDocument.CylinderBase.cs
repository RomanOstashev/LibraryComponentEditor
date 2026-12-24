using System;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed partial class LuaConstructionDocument
    {
        internal Change PrepareCylinderBaseChange(string source, Guid id, string operation, out string error)
        {
            error = "Не удалось безопасно изменить основание цилиндра. Проверьте Lua и комментарии в аргументах.";
            if (!IsCurrent(source) || !LuaPrimitiveSignatures.IsCylinder(operation))
                return null;
            var entry = _snapshot.EditableEntryFor(id);
            if (entry == null || !LuaPrimitiveSignatures.IsCylinder(entry.Operation) || entry.Operation == operation
                || entry.PrimitiveCallOffset < entry.Start)
                return null;
            var before = GetPrimitiveValues(id);
            if (before == null)
                return null;

            string text = PrimitiveLuaEdit.ChangeCylinderBase(source, entry, operation);
            var snapshot = AnalyzeEditedConstruction(text, entry.Name, operation, out int index, ref error);
            if (snapshot == null || !MatchesPublishedResults(snapshot, Model.ResultSolids.Select(node => node.Name)))
                return null;
            var expected = operation == LuaPrimitiveSignatures.EllipticalCylinderOperation
                ? new[] { before[0] }.Concat(before).ToArray()
                : new[] { before[0] }.Concat(before.Skip(2)).ToArray();
            var actual = snapshot.Values.GetPrimitive(index);
            if (actual == null || !actual.SequenceEqual(expected))
                return null;
            return new Change(text, snapshot, entry.Name, actual);
        }
    }
}
