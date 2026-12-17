using System.Runtime.Serialization;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    [DataContract]
    internal sealed class LuaParameterReference
    {
        internal LuaParameterReference(LuaParameterKey group, LuaParameterKey parameter = null)
        {
            Group = group;
            Parameter = parameter;
        }

        [DataMember]
        public LuaParameterKey Group { get; private set; }
        [DataMember]
        public LuaParameterKey Parameter { get; private set; }
    }

    [DataContract]
    internal sealed class LuaParameterKey
    {
        internal LuaParameterKey(string name, int start, int length, int dot = -1)
        {
            Name = name;
            Start = start;
            Length = length;
            Dot = dot;
        }

        [DataMember]
        public string Name { get; private set; }
        [DataMember]
        public int Start { get; private set; }
        [DataMember]
        public int Length { get; private set; }
        [DataMember]
        public int Dot { get; private set; }
    }
}
