using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    // The editor and parser exchange only serializable data.
    [DataContract]
    internal sealed class LuaAnalysis
    {
        internal LuaAnalysis(string diagnostic, LuaConstruction[] constructions, int[] publishedSolids = null,
            LuaPublication publication = null, LuaSolidAddition[] additions = null, int[] otherReferences = null,
            LuaParameterReference[] parameterReferences = null, string[] identifiers = null,
            int parameterInsertionOffset = 0, int[][] localReferences = null)
        {
            Diagnostic = diagnostic;
            Constructions = constructions;
            PublishedSolids = publishedSolids;
            Publication = publication;
            Additions = additions;
            OtherReferences = otherReferences;
            ParameterReferences = parameterReferences;
            Identifiers = identifiers;
            ParameterInsertionOffset = parameterInsertionOffset;
            LocalReferences = localReferences;
        }

        [DataMember]
        public string Diagnostic { get; private set; }
        [DataMember]
        public LuaConstruction[] Constructions { get; private set; }
        [DataMember]
        public int[] PublishedSolids { get; private set; }
        [DataMember]
        public LuaPublication Publication { get; private set; }

        [DataMember]
        public LuaSolidAddition[] Additions { get; private set; }
        [DataMember]
        public int[] OtherReferences { get; private set; }

        [DataMember]
        public LuaParameterReference[] ParameterReferences { get; private set; }

        [DataMember]
        public string[] Identifiers { get; private set; }
        [DataMember]
        public int ParameterInsertionOffset { get; private set; }

        [DataMember]
        public int[][] LocalReferences { get; private set; }

        internal byte[] Serialize()
        {
            using (var stream = new MemoryStream())
            {
                new DataContractSerializer(typeof(LuaAnalysis)).WriteObject(stream, this);
                return stream.ToArray();
            }
        }

        internal static LuaAnalysis Deserialize(byte[] data)
        {
            using (var stream = new MemoryStream(data))
                return (LuaAnalysis)new DataContractSerializer(typeof(LuaAnalysis)).ReadObject(stream);
        }

        internal static LuaAnalysis FromError(string message) => new LuaAnalysis(message, Array.Empty<LuaConstruction>());
    }

    [DataContract]
    internal sealed class LuaPublication
    {
        internal LuaPublication(int offset, int solidOffset, string geometryName, string[] availableSolids, int geometryOffset = -1)
        {
            Offset = offset;
            SolidOffset = solidOffset;
            GeometryName = geometryName;
            AvailableSolids = availableSolids;
            GeometryOffset = geometryOffset;
        }

        [DataMember]
        public int Offset { get; private set; }
        [DataMember]
        public int SolidOffset { get; private set; }
        [DataMember]
        public string GeometryName { get; private set; }
        [DataMember]
        public string[] AvailableSolids { get; private set; }

        [DataMember]
        public int GeometryOffset { get; private set; }
    }

    [DataContract]
    internal sealed class LuaConstruction
    {
        internal LuaConstruction(string name, string operation, ConstructionOutput output, int start, int length,
            int[] inputs, LuaNumber[] numbers, bool consumesInputs = false, int placementOffset = -1,
            string[] comments = null, int parameterScopeOffset = 0, string solidName = null,
            int inlineOrdinal = 0, int declarationStart = -1)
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
            DeclarationStart = declarationStart < 0 ? start : declarationStart;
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

        internal bool IsFragment => Operation == null;
        internal bool IsParameterLocal => Operation == "number" && Numbers[0].ParameterReference >= 0 && !Numbers[0].ToRadians;
    }

    [DataContract]
    internal sealed class LuaSolidAddition
    {
        internal LuaSolidAddition(int body, int geometryOffset, string geometryName, int start, int length,
            int[] visibleInputs, string[] comments, int bodyOffset)
        {
            Body = body;
            BodyOffset = bodyOffset;
            GeometryOffset = geometryOffset;
            GeometryName = geometryName;
            Start = start;
            Length = length;
            VisibleInputs = visibleInputs;
            Comments = comments;
        }

        [DataMember]
        public int Body { get; private set; }

        [DataMember]
        public int BodyOffset { get; private set; }
        [DataMember]
        public int GeometryOffset { get; private set; }
        [DataMember]
        public string GeometryName { get; private set; }
        [DataMember]
        public int Start { get; private set; }
        [DataMember]
        public int Length { get; private set; }
        [DataMember]
        public int[] VisibleInputs { get; private set; }
        [DataMember]
        public string[] Comments { get; private set; }
    }

    [DataContract]
    internal sealed class LuaNumber
    {
        internal LuaNumber(double value, int start, int length, int dependency = -1,
            int parameterReference = -1, bool toRadians = false, string operation = null,
            LuaNumber[] operands = null, string unresolved = null)
        {
            Value = value;
            Start = start;
            Length = length;
            Dependency = dependency;
            ParameterReference = parameterReference;
            ToRadians = toRadians;
            Operation = operation;
            Operands = operands;
            Unresolved = unresolved;
        }

        [DataMember]
        public double Value { get; private set; }
        [DataMember]
        public int Start { get; private set; }
        [DataMember]
        public int Length { get; private set; }
        [DataMember]
        public int Dependency { get; private set; }
        [DataMember]
        public int ParameterReference { get; private set; }
        [DataMember]
        public bool ToRadians { get; private set; }

        [DataMember]
        public string Operation { get; private set; }
        [DataMember]
        public LuaNumber[] Operands { get; private set; }
        [DataMember]
        public string Unresolved { get; private set; }

        internal bool IsFormula => Operation != null;
        internal bool CanEditLiteral => Length > 0 && Dependency < 0 && ParameterReference < 0
            && !ToRadians && !IsFormula && Unresolved == null;

        internal IEnumerable<LuaNumber> Leaves => Operands == null
            ? new[] { this } : Operands.SelectMany(operand => operand.Leaves);
    }
}
