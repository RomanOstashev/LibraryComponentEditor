using System;
using System.Runtime.Serialization;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    [DataContract]
    internal sealed class LuaPublication
    {
        internal LuaPublication(int offset, int solidOffset, string geometryName, string[] availableSolids, int geometryOffset = -1, string[] shadowedGlobals = null, int[] visiblePlacements = null)
        {
            Offset = offset;
            SolidOffset = solidOffset;
            GeometryName = geometryName;
            AvailableSolids = availableSolids;
            GeometryOffset = geometryOffset;
            ShadowedGlobals = shadowedGlobals ?? Array.Empty<string>();
            VisiblePlacements = visiblePlacements ?? Array.Empty<int>();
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
        public string[] ShadowedGlobals { get; private set; }

        [DataMember]
        public int GeometryOffset { get; private set; }
        [DataMember]
        public int[] VisiblePlacements { get; private set; }
    }

    [DataContract]
    internal sealed class LuaSolidAddition
    {
        internal LuaSolidAddition(int body, int geometryOffset, string geometryName, int start, int length,
            int[] visibleInputs, string[] comments, int bodyOffset, int[] visiblePlacements = null)
        {
            Body = body;
            BodyOffset = bodyOffset;
            GeometryOffset = geometryOffset;
            GeometryName = geometryName;
            Start = start;
            Length = length;
            VisibleInputs = visibleInputs;
            VisiblePlacements = visiblePlacements ?? Array.Empty<int>();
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
        public int[] VisiblePlacements { get; private set; }
        [DataMember]
        public string[] Comments { get; private set; }
    }
}
