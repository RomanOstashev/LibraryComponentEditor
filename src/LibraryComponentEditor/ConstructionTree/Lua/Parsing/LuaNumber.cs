using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    [DataContract]
    internal sealed class LuaNumber
    {
        internal LuaNumber(double value, int start, int length, int dependency = -1,
            int parameterReference = -1, bool toRadians = false, string operation = null,
            LuaNumber[] operands = null, string unresolved = null, long? integerValue = null)
        {
            Value = value;
            IntegerValue = integerValue;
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
        public long? IntegerValue { get; private set; }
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
