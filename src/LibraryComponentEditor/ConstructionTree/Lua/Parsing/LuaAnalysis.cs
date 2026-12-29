using System;
using System.IO;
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
            int parameterInsertionOffset = 0, int[][] localReferences = null, StyleFeatures styleFeatures = StyleFeatures.None,
            LuaConstruction[] portPlacements = null, string[] otherPortReferences = null, LuaConstruction[] pipeConnections = null,
            string visualizationDiagnostic = null, string[] unresolvedParameterGroups = null)
        {
            Diagnostic = diagnostic;
            VisualizationDiagnostic = visualizationDiagnostic;
            Constructions = constructions;
            PublishedSolids = publishedSolids;
            Publication = publication;
            Additions = additions;
            OtherReferences = otherReferences;
            ParameterReferences = parameterReferences;
            Identifiers = identifiers;
            ParameterInsertionOffset = parameterInsertionOffset;
            LocalReferences = localReferences;
            UsedStyleFeatures = styleFeatures;
            PortPlacements = portPlacements ?? Array.Empty<LuaConstruction>();
            PipeConnections = pipeConnections ?? Array.Empty<LuaConstruction>();
            OtherPortReferences = otherPortReferences ?? Array.Empty<string>();
            UnresolvedParameterGroups = unresolvedParameterGroups ?? Array.Empty<string>();
        }

        [DataMember]
        public string Diagnostic { get; private set; }
        [DataMember]
        public string VisualizationDiagnostic { get; private set; }

        internal string ModelingDiagnostic => Diagnostic ?? VisualizationDiagnostic;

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
        public string[] UnresolvedParameterGroups { get; private set; }

        [DataMember]
        public string[] Identifiers { get; private set; }
        [DataMember]
        public int ParameterInsertionOffset { get; private set; }

        [DataMember]
        public int[][] LocalReferences { get; private set; }

        [DataMember]
        public StyleFeatures UsedStyleFeatures { get; private set; }

        [DataMember]
        public LuaConstruction[] PortPlacements { get; private set; }

        [DataMember]
        public string[] OtherPortReferences { get; private set; }

        [DataMember]
        public LuaConstruction[] PipeConnections { get; private set; }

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
}
