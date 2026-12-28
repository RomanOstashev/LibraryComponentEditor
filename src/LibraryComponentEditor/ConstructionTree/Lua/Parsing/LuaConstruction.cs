using System.Runtime.Serialization;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    [DataContract]
    internal sealed class LuaConstruction
    {
        internal LuaConstruction(string name, string operation, ConstructionOutput output, int start, int length,
            int[] inputs, LuaNumber[] numbers, bool consumesInputs = false, int placementOffset = -1,
            string[] comments = null, int parameterScopeOffset = 0, string solidName = null,
            int inlineOrdinal = 0, int declarationStart = -1, int portNameOffset = 0, int portNameLength = 0, string pipeThreadSize = null, int pipeConnectorReference = -1, int pipeThreadReference = -1, int[] visibleBodies = null, int[] operandOffsets = null, int[] operandLengths = null, int primitiveCallOffset = -1, int prismTableOffset = -1, int prismTableLength = 0, int placementReference = -1, int placementArgumentOffset = -1, int placementArgumentLength = 0, int[] visiblePlacements = null)
        {
            Name = name;
            Operation = operation;
            Output = output;
            Start = start;
            Length = length;
            Inputs = inputs;
            Numbers = numbers;
            ConsumesInputs = consumesInputs;
            PlacementOffset = placementOffset;
            Comments = comments;
            ParameterScopeOffset = parameterScopeOffset;
            SolidName = solidName ?? name;
            InlineOrdinal = inlineOrdinal;
            PortNameOffset = portNameOffset;
            PortNameLength = portNameLength;
            PipeThreadSize = pipeThreadSize;
            PipeConnectorReference = pipeConnectorReference;
            PipeThreadReference = pipeThreadReference;
            VisibleBodies = visibleBodies;
            OperandOffsets = operandOffsets;
            OperandLengths = operandLengths;
            DeclarationStart = declarationStart < 0 ? start : declarationStart;
            PrimitiveCallOffset = primitiveCallOffset;
            PrismTableOffset = prismTableOffset;
            PrismTableLength = prismTableLength;
            PlacementReference = placementReference;
            PlacementArgumentOffset = placementArgumentOffset;
            PlacementArgumentLength = placementArgumentLength;
            VisiblePlacements = visiblePlacements;
        }

        [DataMember]
        public string Name { get; private set; }
        [DataMember]
        public string Operation { get; private set; }
        [DataMember]
        public ConstructionOutput Output { get; private set; }
        [DataMember]
        public int Start { get; private set; }
        [DataMember]
        public int Length { get; private set; }
        [DataMember]
        public int[] Inputs { get; private set; }
        [DataMember]
        public LuaNumber[] Numbers { get; private set; }
        [DataMember]
        public bool ConsumesInputs { get; private set; }
        [DataMember]
        public int PlacementOffset { get; private set; }
        [DataMember]
        public string[] Comments { get; private set; }

        [DataMember]
        public int ParameterScopeOffset { get; private set; }

        [DataMember]
        public string SolidName { get; private set; }

        [DataMember]
        public int InlineOrdinal { get; private set; }

        [DataMember]
        public int DeclarationStart { get; private set; }

        [DataMember]
        public int PortNameOffset { get; private set; }

        [DataMember]
        public int PortNameLength { get; private set; }

        [DataMember]
        public string PipeThreadSize { get; private set; }

        [DataMember]
        public int PipeConnectorReference { get; private set; }

        [DataMember]
        public int PipeThreadReference { get; private set; }

        [DataMember]
        public int[] VisibleBodies { get; private set; }
        [DataMember]
        public int[] OperandOffsets { get; private set; }
        [DataMember]
        public int[] OperandLengths { get; private set; }

        [DataMember]
        public int PrimitiveCallOffset { get; private set; }

        [DataMember]
        public int PrismTableOffset { get; private set; }

        [DataMember]
        public int PrismTableLength { get; private set; }

        [DataMember]
        public int PlacementReference { get; private set; }

        [DataMember]
        public int PlacementArgumentOffset { get; private set; }

        [DataMember]
        public int PlacementArgumentLength { get; private set; }

        [DataMember]
        public int[] VisiblePlacements { get; private set; }

        internal int DimensionCount => LuaPrimitiveSignatures.DimensionCount(Operation,
            Numbers.Length + (PlacementOffset >= 0 || PlacementReference >= 0 ? 3 : 0));

        internal bool IsBasis => Output == ConstructionOutput.Auxiliary && LuaPrimitiveSignatures.IsBasisOperation(Operation);
        // A standalone mutating call creates a version of the same Lua
        // binding, rather than a declaration or an expression suffix.
        internal bool IsStandaloneMutation => Operation == LuaPrimitiveSignatures.TangentEdgesOperation &&
            InlineOrdinal == 0 && Name != SolidName;

        internal bool IsFragment => Operation == null;
        internal bool IsParameterLocal => Operation == "number" && Numbers[0].ParameterReference >= 0 && !Numbers[0].ToRadians;
    }
}
