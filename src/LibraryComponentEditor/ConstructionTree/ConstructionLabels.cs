using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ConstructionTree
{
    // Shared presentation vocabulary for the construction tree and modeling card.
    // The operation signatures remain independent from UI labels.
    internal static class ConstructionLabels
    {
        internal static string Action(string operation, ConstructionOutput output = ConstructionOutput.Solid) =>
            operation == LuaPrimitiveSignatures.RotateOperation ? "Поворот"
            : operation == LuaPrimitiveSignatures.TransformOperation ? "Преобразование по системе координат"
            : operation == LuaPrimitiveSignatures.ShiftOperation ? "Перемещение"
            : operation == LuaPrimitiveSignatures.TangentEdgesOperation ? "Касательные рёбра"
            : operation == LuaPrimitiveSignatures.ScaleOperation ? "Масштабирование"
            : operation == LuaPrimitiveSignatures.CloneOperation ? (output == ConstructionOutput.Auxiliary ? "Копия системы координат" : "Копия тела")
            : operation == LuaPrimitiveSignatures.SubtractOperation ? "Вычитание"
            : operation == LuaPrimitiveSignatures.UniteOperation ? "Объединение"
            : operation == LuaPrimitiveSignatures.IntersectOperation ? "Пересечение" : null;

        internal static string Placement(string operation) => LuaPrimitiveSignatures.UsesCenterPoint(operation)
            ? "Центр" : "Система координат";

        internal static string BooleanOperand(string operation, int index) =>
            operation == LuaPrimitiveSignatures.SubtractOperation
                ? (index == 0 ? "Исходное тело" : "Режущее тело") : $"Операнд {index + 1}";
    }
}
