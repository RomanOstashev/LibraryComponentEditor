using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal static class ConstructionDraftFactory
    {
        private static readonly string[] BlockFields = { "Размер X", "Размер Y", "Размер Z" };
        private static readonly string[] SphereFields = { "Радиус" };
        private static readonly string[] CenterFields = { "X центра", "Y центра", "Z центра" };
        private static readonly string[] CylinderFields = { "Радиус", "Высота" };
        private static readonly string[] ShiftFields = { "Смещение X", "Смещение Y", "Смещение Z" };
        private static readonly string[] RotationFields =
            { "X точки оси", "Y точки оси", "Z точки оси", "X направления", "Y направления", "Z направления", "Угол" };
        private static readonly string[] OriginFields = { "X основания", "Y основания", "Z основания" };

        internal static ConstructionDraft FromEditable(string sourceText, Guid targetId, EditableConstruction construction) =>
            Create(sourceText, construction.Operation, targetId, construction.Values, construction.ReadOnly,
                construction.Bindable, construction.BoundParameters, construction.Formulas, construction.InputId);

        internal static ConstructionDraft Create(string sourceText, string operation, Guid? targetId = null,
            double[] initial = null, bool[] readOnly = null, bool[] bindable = null,
            StyleParameterOption[] boundParameters = null, string[] formulas = null, Guid? inputId = null)
        {
            if (operation == LuaPrimitiveSignatures.CloneOperation)
                return new ConstructionDraft(sourceText, operation, targetId, inputId);

            bool cylinder = operation == LuaPrimitiveSignatures.CylinderOperation;
            bool sphere = LuaPrimitiveSignatures.UsesCenterPoint(operation);
            bool rotate = operation == LuaPrimitiveSignatures.RotateOperation;
            bool transform = LuaPrimitiveSignatures.IsTransform(operation);

            var names = rotate ? RotationFields : transform ? ShiftFields
                : (sphere ? SphereFields : cylinder ? CylinderFields : BlockFields).Concat(sphere ? CenterFields : OriginFields).ToArray();
            var defaults = rotate ? new[] { 0d, 0, 0, 0, 0, 1, 0 }
                : transform ? new[] { 0d, 0, 0 }
                : sphere ? new[] { 100d, 0, 0, 0 }
                : cylinder ? new[] { 100d, 100, 0, 0, 0 } : new[] { 100d, 100, 100, 0, 0, 0 };
            var values = initial ?? defaults;
            int positiveCount = LuaPrimitiveSignatures.Dimensions(operation).Count;
            var fields = names.Select((name, i) =>
                new DraftField(name, values[i], defaults[i], i < positiveCount,
                    readOnly?[i] == true, (!rotate || LuaPrimitiveSignatures.IsRotationExpression(operation, i)) && bindable?[i] != false, boundParameters?[i], formulas?[i],
                    rotate && i >= 3 ? (i == 6 ? "°" : "") : "мм")).ToArray();
            return new ConstructionDraft(sourceText, operation, targetId, inputId, fields);
        }
    }
}
