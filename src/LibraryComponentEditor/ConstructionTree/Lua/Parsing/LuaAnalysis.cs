using System;
using System.IO;
using System.Runtime.Serialization;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    // Only serializable data crosses the Lua parser AppDomain boundary.
    [DataContract]
    internal sealed class LuaAnalysis
    {
        internal LuaAnalysis(string diagnostic, LuaConstruction[] constructions, int[] publishedSolids = null,
            LuaPublication publication = null, LuaSolidAddition[] additions = null, int[] otherReferences = null)
        {
            Diagnostic = diagnostic;
            Constructions = constructions;
            PublishedSolids = publishedSolids;
            Publication = publication;
            Additions = additions;
            OtherReferences = otherReferences;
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
        internal LuaPublication(int offset, int solidOffset, string geometryName, string[] identifiers, string[] availableSolids)
        {
            Offset = offset;
            SolidOffset = solidOffset;
            GeometryName = geometryName;
            Identifiers = identifiers;
            AvailableSolids = availableSolids;
        }

        [DataMember]
        public int Offset { get; private set; }
        [DataMember]
        public int SolidOffset { get; private set; }
        [DataMember]
        public string GeometryName { get; private set; }
        [DataMember]
        public string[] Identifiers { get; private set; }
        [DataMember]
        public string[] AvailableSolids { get; private set; }
    }

    [DataContract]
    internal sealed class LuaConstruction
    {
        internal LuaConstruction(string name, string operation, ConstructionOutput output, int start, int length,
            int[] inputs, LuaNumber[] numbers, bool consumesInputs = false, int placementOffset = -1,
            string[] comments = null)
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

        internal bool IsFragment => Operation == null;
    }

    [DataContract]
    internal sealed class LuaSolidAddition
    {
        internal LuaSolidAddition(int body, int geometryOffset, string geometryName, int start, int length,
            int[] visibleInputs, string[] comments)
        {
            Body = body;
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
        internal LuaNumber(double value, int start, int length, int dependency = -1)
        {
            Value = value;
            Start = start;
            Length = length;
            Dependency = dependency;
        }

        [DataMember]
        public double Value { get; private set; }
        [DataMember]
        public int Start { get; private set; }
        [DataMember]
        public int Length { get; private set; }
        [DataMember]
        public int Dependency { get; private set; }
    }
}
