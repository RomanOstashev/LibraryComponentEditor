using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed class ConstructionDraft
    {
        public ConstructionDraft(string sourceText, string operation, Guid? targetId, Guid? inputId, params DraftField[] fields)
        {
            SourceText = sourceText;
            TargetId = targetId;
            InputId = inputId;
            Fields = Array.AsReadOnly(fields);
            Operation = operation;
        }

        internal static ConstructionDraft ForPort(string name, string title, string source, bool placed, string[] fields)
        {
            string[] groups = { "Начало", "Локальная Z", "Локальная X" };
            string[] axes = { "X", "Y", "Z" };
            var draft = new ConstructionDraft(source, null, null, null, fields.Select((text, index) =>
            {
                string label = $"{groups[index / 3]}: {axes[index % 3]}";
                return new DraftField(label, 0, 0, false, false, true, null, null,
                    index < 3 ? "мм" : "", initialExpression: text);
            }).ToArray());
            draft.PortName = name;
            draft.PortTitle = title;
            draft.IsPlacedPort = placed;
            return draft;
        }

        internal string PortName { get; private set; }
        internal string PortTitle { get; private set; }
        internal bool IsPlacedPort { get; private set; }
        internal bool IsPort => PortName != null;
        internal string SourceText { get; }
        internal string Operation { get; }
        internal Guid? TargetId { get; }
        internal Guid? InputId { get; }
        public bool IsRotation => Operation == LuaPrimitiveSignatures.RotateOperation;
        internal bool IsPrimitive => LuaPrimitiveSignatures.HasEditablePlacement(Operation);
        internal bool IsTransform => LuaPrimitiveSignatures.IsTransform(Operation);
        internal bool IsClone => Operation == LuaPrimitiveSignatures.CloneOperation;
        public string Header => IsPort ? "Параметры порта" : ActionHeader(Operation);
        internal static string ActionHeader(string operation) =>
            operation == LuaPrimitiveSignatures.RotateOperation ? "Поворот"
            : operation == LuaPrimitiveSignatures.ShiftOperation ? "Перемещение"
            : operation == LuaPrimitiveSignatures.CloneOperation ? "Копия тела" : "Параметры тела";
        public IReadOnlyList<DraftField> Fields { get; }
        internal bool HasChanges => Fields.Any(field => field.HasChanges);
        internal int OriginIndex => Fields.Count - 3;

        internal void KeepLiteralEdits(ConstructionDraft previous, int editedIndex, int editedCount)
        {
            for (int i = 0; i < Fields.Count; i++)
                if ((i < editedIndex || i >= editedIndex + editedCount)
                    && !Fields[i].IsReadOnly && previous.Fields[i].HasChanges)
                    Fields[i].Text = previous.Fields[i].Text;
        }

        internal StyleParameterOption[] ParameterBindings => Fields.Select(field => field.Parameter).ToArray();

        internal string[] Formulas => Fields.Select(field => field.Formula).ToArray();

        internal ConstructionEditRequest CreateEdit(double[] values, bool forcePlacement = false) =>
            new ConstructionEditRequest(SourceText, Operation, TargetId, values, ParameterBindings, Formulas,
                InputId, forcePlacement);

        internal bool TryReadValues(StyleParameterValues parameters, out double[] values, out string error, int omit = -1, Point3D? origin = null)
        {
            values = new double[Fields.Count];
            int fieldCount = origin.HasValue ? OriginIndex : Fields.Count;
            for (int i = 0; i < fieldCount; i++)
            {
                if (i == omit)
                {
                    values[i] = 1;
                    continue;
                }
                if (Fields[i].TryRead(parameters, out values[i]))
                    continue;

                var field = Fields[i];
                error = field.Parameter == null ? $"Проверьте значение поля «{field.Label}»."
                    : $"Параметр «{field.ParameterPath}» недоступен или его значение не подходит для поля «{field.Label}».";
                return false;
            }

            if (origin.HasValue)
                SetOrigin(values, origin.Value);
            error = null;
            return true;
        }

        internal static void SetOrigin(double[] values, Point3D point)
        {
            int index = values.Length - 3;
            values[index] = point.X;
            values[index + 1] = point.Y;
            values[index + 2] = point.Z;
        }
    }
}
