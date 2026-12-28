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
        private static readonly string[] ScaleFields = { "Неподвижная точка X", "Неподвижная точка Y", "Неподвижная точка Z", "Коэффициент X", "Коэффициент Y", "Коэффициент Z" };
        private static readonly string[] RotationFields =
            { "X точки оси", "Y точки оси", "Z точки оси", "X направления", "Y направления", "Z направления", "Угол" };
        private static readonly string[] OriginFields = { "X основания", "Y основания", "Z основания" };

        internal static string[] PrimitiveFields(string operation, int dimensionCount = 7)
        {
            var dimensions = operation == LuaPrimitiveSignatures.PrismOperation
                ? new[] { "Высота" }.Concat(Enumerable.Range(1, (dimensionCount - 1) / 2)
                    .SelectMany(i => new[] { $"Вершина {i} · X", $"Вершина {i} · Y" })).ToArray()
                : operation == LuaPrimitiveSignatures.SphereOperation ? SphereFields
                : operation == LuaPrimitiveSignatures.EllipticalCylinderOperation ? EllipticalCylinderFields
                : operation == LuaPrimitiveSignatures.PyramidOperation ? PyramidFields
                : LuaPrimitiveSignatures.HasCircularBase(operation) ? RadiusHeightFields : BlockFields;
            return dimensions.Concat(LuaPrimitiveSignatures.UsesCenterPoint(operation) ? CenterFields : OriginFields).ToArray();
        }

        internal static ConstructionDraft FromEditable(string sourceText, Guid targetId, EditableConstruction construction)
        {
            var draft = Create(sourceText, construction.Operation, targetId, construction.Values, construction.ReadOnly,
                construction.Bindable, construction.BoundParameters, construction.Formulas, construction.InputId);
            draft.SetInitialPlacement(construction.PlacementId);
            return draft;
        }

        internal static ConstructionDraft Create(string sourceText, string operation, Guid? targetId = null,
            double[] initial = null, bool[] readOnly = null, bool[] bindable = null,
            StyleParameterOption[] boundParameters = null, string[] formulas = null, Guid? inputId = null)
        {
            if (operation == LuaPrimitiveSignatures.CloneOperation || operation == LuaPrimitiveSignatures.TransformOperation)
                return new ConstructionDraft(sourceText, operation, targetId, inputId);

            bool basis = operation == LuaPrimitiveSignatures.PlacementOperation;
            bool scale = operation == LuaPrimitiveSignatures.ScaleOperation;
            bool rotate = operation == LuaPrimitiveSignatures.RotateOperation;
            bool transform = LuaPrimitiveSignatures.IsTransform(operation);

            bool prism = operation == LuaPrimitiveSignatures.PrismOperation;
            int dimensions = prism ? (initial?.Length ?? 10) - 3 : LuaPrimitiveSignatures.Dimensions(operation).Count;
            var names = basis ? new[] { "Начало X", "Начало Y", "Начало Z", "Вектор Z · X", "Вектор Z · Y", "Вектор Z · Z", "Вектор X · X", "Вектор X · Y", "Вектор X · Z" }
                : rotate ? RotationFields : scale ? ScaleFields : transform ? ShiftFields : PrimitiveFields(operation, dimensions);
            var defaults = basis ? PlacementBasis.Identity : rotate ? new[] { 0d, 0, 0, 0, 0, 1, 0 }
                : scale ? new[] { 0d, 0, 0, 1, 1, 1 }
                : prism && initial == null ? new[] { 100d, -50, -50, 50, -50, 0, 50, 0, 0, 0 }
                : names.Select((name, i) => LuaPrimitiveSignatures.IsPositiveDimension(operation, i, dimensions) ? 100d : 0d).ToArray();
            var values = initial ?? defaults;
            var fields = names.Select((name, i) =>
                new DraftField(name, values[i], defaults[i], scale && i >= 3 || LuaPrimitiveSignatures.IsPositiveDimension(operation, i, dimensions),
                    readOnly?[i] == true, (!rotate || LuaPrimitiveSignatures.IsRotationExpression(operation, i)) && bindable?[i] != false, boundParameters?[i], formulas?[i],
                    (basis || scale) && i >= 3 ? "" : rotate && i >= 3 ? (i == 6 ? "°" : "") : "мм")).ToArray();
            return new ConstructionDraft(sourceText, operation, targetId, inputId, fields);
        }
    }
}
