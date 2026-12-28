using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    internal sealed partial class ConstructionDraft
    {
        public ConstructionDraft(string sourceText, string operation, Guid? targetId, Guid? inputId, params DraftField[] fields)
        {
            SourceText = sourceText;
            TargetId = targetId;
            InputId = inputId;
            Fields = Array.AsReadOnly(fields);
            Operation = _initialOperation = operation;
            InitializePrismVertices();
        }

        internal static ConstructionDraft ForPort(string name, string source, bool placed, string[] fields)
        {
            var draft = new ConstructionDraft(source, null, null, null, fields.Select((text, index) =>
                new DraftField(PortPlacementFields.Label(index), 0, 0, false, false, true, null, null,
                    index < 3 ? "мм" : "", initialExpression: text)).ToArray());
            draft.PortName = name;
            draft.IsPlacedPort = placed;
            return draft;
        }

        internal IReadOnlyList<(Guid Id, string Name)> BooleanChoices { get; private set; } =
            Array.Empty<(Guid, string)>();
        internal string BooleanParameterSnapshot { get; private set; }
        internal Guid[] BooleanOperands { get; private set; } = Array.Empty<Guid>();
        internal bool IsBoolean => LuaPrimitiveSignatures.IsBoolean(Operation);

        private Guid[] _savedBooleanOperands = Array.Empty<Guid>();

        internal static ConstructionDraft ForBoolean(string source, string operation, IReadOnlyList<(Guid Id, string Name)> choices,
            string parameterSnapshot, Guid? target = null, Guid[] savedOperands = null)
        {
            var operands = savedOperands ?? (operation == LuaPrimitiveSignatures.SubtractOperation
                ? Array.Empty<Guid>() : choices.Select(choice => choice.Id).ToArray());
            return new ConstructionDraft(source, operation, target, null)
            {
                BooleanChoices = choices,
                BooleanParameterSnapshot = parameterSnapshot,
                BooleanOperands = operands.ToArray(),
                _savedBooleanOperands = target.HasValue ? operands.ToArray() : Array.Empty<Guid>()
            };
        }

        internal void ChooseBooleanOperand(int index, Guid id)
        {
            if (Operation != LuaPrimitiveSignatures.SubtractOperation || index < 0 || index > 1 ||
                !BooleanChoices.Any(choice => choice.Id == id))
                return;
            if (BooleanOperands.Length == 0)
            {
                // In a new subtraction there are exactly two explicitly selected bodies.
                Guid other = BooleanChoices.Single(choice => choice.Id != id).Id;
                BooleanOperands = index == 0 ? new[] { id, other } : new[] { other, id };
                return;
            }
            var operands = BooleanOperands.ToArray();
            if (operands[1 - index] == id)
                operands[1 - index] = operands[index]; // Swap roles; never allow identical operands.
            operands[index] = id;
            BooleanOperands = operands;
        }

        internal string PortName { get; private set; }
        internal bool IsPlacedPort { get; private set; }
        internal bool IsPort => PortName != null;
        internal bool IsBasisTransform { get; set; }
        internal bool IsScale => Operation == LuaPrimitiveSignatures.ScaleOperation;
        internal bool IsDeferredSolidTransform => LuaPrimitiveSignatures.IsSolidOnlyTransform(Operation);
        internal bool ConfirmsBySceneClick => IsBoolean || UsesDeferredEdits && (!IsTransform || IsDeferredSolidTransform);
        internal bool UsesDeferredEdits => IsDeferredSolidTransform || IsPrism || IsPlacementBasis || IsBasisTransform || HasPlacementBindingChange;
        internal bool UsesModelParameterSnapshot => IsDeferredSolidTransform || IsPrism || IsPlacementBasis || IsBasisTransform || SupportsNamedPlacement;
        internal bool RefreshesFromModelSnapshot => UsesModelParameterSnapshot &&
            (IsDeferredSolidTransform || IsPrism || IsPlacementBasis || IsBasisTransform && TargetId.HasValue ||
                PlacementId.HasValue || HasPlacementBindingChange);
        internal bool[] DeferredLiteralOverrides => UsesDeferredEdits ? Fields.Select(field => field.HasLiteralOverride).ToArray() : null;
        internal string ModelParameterSnapshot { get; private set; }
        internal void CaptureModelParameters(string snapshot) => ModelParameterSnapshot = snapshot;
        internal bool RequiresDeferredDiscardConfirmation => IsPort || UsesDeferredEdits;
        internal string SourceText { get; private set; }

        internal void RefreshPortSource(string source)
        {
            if (IsPort)
                SourceText = source;
        }
        private readonly string _initialOperation;
        internal string Operation { get; private set; }
        internal Guid? TargetId { get; }
        internal Guid? InputId { get; }
        public bool IsRotation => Operation == LuaPrimitiveSignatures.RotateOperation;
        internal bool IsPrimitive => LuaPrimitiveSignatures.HasEditablePlacement(Operation);
        internal bool IsTransform => LuaPrimitiveSignatures.IsTransform(Operation);
        internal bool IsClone => Operation == LuaPrimitiveSignatures.CloneOperation;
        public string Header => IsPort ? "Параметры порта" : IsPlacementBasis ? "Система координат" : ActionHeader(Operation);
        internal static string ActionHeader(string operation) =>
            ConstructionLabels.Action(operation) ?? "Параметры тела";
        public IReadOnlyList<DraftField> Fields { get; private set; }
        internal bool HasChanges => IsBoolean
            ? !TargetId.HasValue || !_savedBooleanOperands.SequenceEqual(BooleanOperands)
            : Operation != _initialOperation || HasPlacementBindingChange || HasPrismTopologyChanges || Fields.Any(field => field.HasChanges);
        internal int OriginIndex => Fields.Count - 3;

        internal bool ChangeNewCylinderBase(string operation)
        {
            if (TargetId.HasValue || !LuaPrimitiveSignatures.IsCylinder(Operation) ||
                !LuaPrimitiveSignatures.IsCylinder(operation) || operation == Operation)
                return false;
            var newFields = LuaPrimitiveSignatures.CylinderArgumentsForBase(Fields, operation);
            var labels = ConstructionDraftFactory.PrimitiveFields(operation);
            for (int i = 0; i < newFields.Length; i++)
                if (newFields[i].Label != labels[i])
                    newFields[i] = newFields[i].WithLabel(labels[i]);
            Operation = operation;
            Fields = Array.AsReadOnly(newFields);
            return true;
        }

        internal void KeepLiteralEdits(ConstructionDraft previous, int editedIndex, int editedCount)
        {
            if (previous.Operation != Operation || previous.Fields.Count != Fields.Count)
                return;
            for (int i = 0; i < Fields.Count; i++)
                if ((i < editedIndex || i >= editedIndex + editedCount)
                    && !Fields[i].IsReadOnly && previous.Fields[i].HasChanges)
                    Fields[i].Text = previous.Fields[i].Text;
        }

        internal StyleParameterOption[] ParameterBindings => Fields.Select(field => field.Parameter).ToArray();

        internal string[] Formulas => Fields.Select(field => field.Formula).ToArray();

        internal ConstructionEditRequest CreateEdit(double[] values, bool forcePlacement = false,
            StyleParameterOption[] bindings = null, string[] formulas = null) =>
            new ConstructionEditRequest(SourceText, Operation, TargetId, values, bindings ?? ParameterBindings, formulas ?? Formulas,
                InputId, forcePlacement, BooleanOperands, ModelParameterSnapshot ?? BooleanParameterSnapshot, PrismEditMap, DeferredLiteralOverrides, PlacementId, HasPlacementBindingChange);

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
