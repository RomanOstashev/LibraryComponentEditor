using System;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal static class ConstructionDraftFactory
    {
        private static readonly string[] BlockFields = { "Размер X", "Размер Y", "Размер Z" };
        private static readonly string[] PyramidFields = { "Ширина", "Глубина", "Высота" };
        private static readonly string[] SphereFields = { "Радиус" };
        private static readonly string[] CenterFields = { "X центра", "Y центра", "Z центра" };
        private static readonly string[] RadiusHeightFields = { "Радиус", "Высота" };
        private static readonly string[] EllipticalCylinderFields = { "Полуось X", "Полуось Y", "Высота" };
        private static readonly string[] ShiftFields = { "Смещение X", "Смещение Y", "Смещение Z" };
        private static readonly string[] RotationFields =
            { "X точки оси", "Y точки оси", "Z точки оси", "X направления", "Y направления", "Z направления", "Угол" };
        private static readonly string[] OriginFields = { "X основания", "Y основания", "Z основания" };

        internal static string[] PrimitiveFields(string operation)
        {
            var dimensions = operation == LuaPrimitiveSignatures.SphereOperation ? SphereFields
                : operation == LuaPrimitiveSignatures.EllipticalCylinderOperation ? EllipticalCylinderFields
                : operation == LuaPrimitiveSignatures.PyramidOperation ? PyramidFields
                : LuaPrimitiveSignatures.HasCircularBase(operation) ? RadiusHeightFields : BlockFields;
            return dimensions.Concat(LuaPrimitiveSignatures.UsesCenterPoint(operation) ? CenterFields : OriginFields).ToArray();
        }

        internal static ConstructionDraft FromEditable(string sourceText, Guid targetId, EditableConstruction construction) =>
            Create(sourceText, construction.Operation, targetId, construction.Values, construction.ReadOnly,
                construction.Bindable, construction.BoundParameters, construction.Formulas, construction.InputId);

        internal static ConstructionDraft Create(string sourceText, string operation, Guid? targetId = null,
            double[] initial = null, bool[] readOnly = null, bool[] bindable = null,
            StyleParameterOption[] boundParameters = null, string[] formulas = null, Guid? inputId = null)
        {
            if (operation == LuaPrimitiveSignatures.CloneOperation)
                return new ConstructionDraft(sourceText, operation, targetId, inputId);

            bool rotate = operation == LuaPrimitiveSignatures.RotateOperation;
            bool transform = LuaPrimitiveSignatures.IsTransform(operation);

            int positiveCount = LuaPrimitiveSignatures.Dimensions(operation).Count;
            var names = rotate ? RotationFields : transform ? ShiftFields : PrimitiveFields(operation);
            var defaults = rotate ? new[] { 0d, 0, 0, 0, 0, 1, 0 }
                : names.Select((name, i) => i < positiveCount ? 100d : 0d).ToArray();
            var values = initial ?? defaults;
            var fields = names.Select((name, i) =>
                new DraftField(name, values[i], defaults[i], i < positiveCount,
                    readOnly?[i] == true, (!rotate || LuaPrimitiveSignatures.IsRotationExpression(operation, i)) && bindable?[i] != false, boundParameters?[i], formulas?[i],
                    rotate && i >= 3 ? (i == 6 ? "°" : "") : "мм")).ToArray();
            return new ConstructionDraft(sourceText, operation, targetId, inputId, fields);
        }
    }
}
